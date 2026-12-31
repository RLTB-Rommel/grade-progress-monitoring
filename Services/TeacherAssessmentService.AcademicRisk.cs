using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GradeProgressMonitoring.Data;
using GradeProgressMonitoring.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;

namespace GradeProgressMonitoring.Services
{
    public sealed partial class TeacherAssessmentService
    {
        // Only minimum academic advising information is visible to this teacher.
        // Never expose private submission details, registered email or failure declarations.
        public sealed record RiskProfileSummary(
            string Program, int FirstAdmissionYear, string FirstAdmissionTerm,
            int CurrentSchoolYear, string CurrentTerm, int YearLevel,
            string EnrollmentStatus, DateTimeOffset SubmittedAtUtc);

        public sealed record AcademicRiskRow(
            int EnrollmentId, string StudentNo, string StudentName,
            decimal? Standing, string? GradeEquivalent, bool? Passing, decimal AssessedWeight,
            string GradeStatus, int? Pending, int? OverdueUnencoded,
            AttendanceMonitoringRules.Summary? Attendance,
            string AttendanceStatus,
            ResidencyAlert Residency, string? Program, int? MaximumYears,
            DateOnly? LastEligibleDate, DateOnly? VerifiedOn, int? RemainingDays,
            string ProfileStatus, RiskProfileSummary? Profile,
            RetentionSummary Retention, AcademicRiskLevel Risk, IReadOnlyList<string> Signals, IReadOnlyList<string> DataGaps);

        public sealed record AcademicRiskPageData(ClassOffering Offering, DateTimeOffset AsOf,
            string GradingStatus, AttendancePolicy? AttendancePolicy,
            int ConductedMeetings, RetentionPolicy RetentionPolicy, IReadOnlyList<AcademicRiskRow> Students);

        private sealed record RiskGrade(GradeComputationService.GradeResult? Result,
            string Status, int? Pending, int? Overdue);

        public async Task<AcademicRiskPageData> GetAcademicRiskAsync(ClaimsPrincipal actor,
            int classId, CancellationToken ct = default)
        {
            if (actor.Identity?.IsAuthenticated != true)
                throw new UnauthorizedAccessException("Teacher authentication is required.");

            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            // Consistent read snapshot; no grade or attendance writes.
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var access = await RequireTeacherAsync(actor, classId, db, users, ct);
            var now = DateTimeOffset.UtcNow;
            var today = AcademicRiskRules.PhilippineDate(now);

            var enrollments = await db.Enrollments.AsNoTracking()
                .Where(e => e.ClassOfferingId == classId)
                .OrderBy(e => e.StudentName).ThenBy(e => e.StudentNo).ToListAsync(ct);
            var linkedIds = enrollments.Where(e => !string.IsNullOrWhiteSpace(e.StudentUserId))
                .Select(e => e.StudentUserId!).Distinct().ToList();

            // Scope every assessment, attendance and residency lookup to this
            // authorized class and its linked student identities.
            ActiveConfiguration? active = null;
            string gradingStatus = "No active grading configuration";
            try
            {
                active = await LoadActiveAsync(db, access, ct);
                if (active is not null) gradingStatus = "Approved grading configuration active";
            }
            catch (Exception ex) when (ex is InvalidOperationException or JsonException)
            {
                gradingStatus = "Grading configuration requires review";
            }

            var components = active?.Components.Where(c => c.IsEnabled).ToList()
                ?? new List<GradingComponent>();
            var componentIds = components.Select(c => c.GradingComponentId).ToList();
            var items = await db.ComponentItems.AsNoTracking()
                .Where(i => componentIds.Contains(i.GradingComponentId)).ToListAsync(ct);
            var itemIds = items.Select(i => i.ComponentItemId).ToList();
            var legacyScores = await db.ScoreEntries.AsNoTracking()
                .Where(s => itemIds.Contains(s.ComponentItemId) && linkedIds.Contains(s.StudentUserId))
                .Select(s => new { s.StudentUserId, s.ComponentItemId }).ToListAsync(ct);
            var legacyLab = await db.LabActivitySubmissions.AsNoTracking()
                .Where(s => itemIds.Contains(s.ComponentItemId) && linkedIds.Contains(s.StudentUserId))
                .Select(s => new { s.StudentUserId, s.ComponentItemId }).ToListAsync(ct);
            var legacyByStudent = legacyScores.Concat(legacyLab)
                .ToLookup(s => s.StudentUserId, s => s.ComponentItemId);
            var scores = await db.AssessmentScoreRecords.AsNoTracking()
                .Where(s => s.ClassOfferingId == classId).ToListAsync(ct);
            var scoresByEnrollment = scores.ToLookup(s => s.EnrollmentId);

            var meetings = await db.AttendanceMeetings.AsNoTracking()
                .Where(m => m.ClassOfferingId == classId).ToListAsync(ct);
            int conducted = meetings.Count(m => m.Status == AttendanceMeetingStatus.Conducted);
            var records = await db.AttendanceRecords.AsNoTracking()
                .Where(r => r.ClassOfferingId == classId).ToListAsync(ct);
            var byEnrollment = records.ToLookup(r => r.EnrollmentId);
            var policy = await db.ClassAttendancePolicies.AsNoTracking()
                .Where(a => a.ClassOfferingId == classId && a.AttendancePolicy.PublishedAtUtc != null)
                .Select(a => a.AttendancePolicy).SingleOrDefaultAsync(ct);

            // Check the institutional identity association without returning
            // other classes, names or grades. Conflicting account/number links
            // suppress a residency indicator until the registrar resolves them.
            var rosterNumbers = enrollments.Select(e => AcademicRiskRules.NormalizeStudentNumber(e.StudentNo))
                .Where(n => n.Length > 0).Distinct().ToList();
            var identityLinks = await db.Enrollments.AsNoTracking()
                .Where(e => e.StudentUserId != null &&
                    (linkedIds.Contains(e.StudentUserId) || rosterNumbers.Contains(e.StudentNo.Trim().ToUpper())))
                .Select(e => new { e.StudentUserId, e.StudentNo }).ToListAsync(ct);
            var numbersByAccount = identityLinks.Where(e => !string.IsNullOrWhiteSpace(e.StudentUserId))
                .GroupBy(e => e.StudentUserId!).ToDictionary(g => g.Key,
                    g => g.Select(e => AcademicRiskRules.NormalizeStudentNumber(e.StudentNo)).Distinct().Count());
            var accountsByNumber = identityLinks.Where(e => !string.IsNullOrWhiteSpace(e.StudentUserId))
                .GroupBy(e => AcademicRiskRules.NormalizeStudentNumber(e.StudentNo)).ToDictionary(g => g.Key,
                    g => g.Select(e => e.StudentUserId!).Distinct().Count());

            // A former/non-student role cannot supply an advising profile.
            // Restrict the query to student identities already linked to this class.
            var activeStudentIds = (await (
                from ur in db.UserRoles.AsNoTracking()
                join role in db.Roles.AsNoTracking() on ur.RoleId equals role.Id
                where linkedIds.Contains(ur.UserId) && role.Name == "Student"
                select ur.UserId).Distinct().ToListAsync(ct)).ToHashSet(StringComparer.Ordinal);
            var profiles = await ReadRiskProfileSummariesAsync(db, classId, ct);

            var residencySnapshots = await db.StudentResidencySnapshots.AsNoTracking()
                .Where(r => linkedIds.Contains(r.StudentUserId)).ToListAsync(ct);
            var residencyByIdentity = residencySnapshots.GroupBy(r => (r.StudentUserId, r.StudentNumber))
                .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Revision).First());

            var retentionPolicy = ReadRetentionPolicy(scope.ServiceProvider);
            var academicTerms = await db.StudentAcademicTermSnapshots.AsNoTracking()
                .Where(r => linkedIds.Contains(r.StudentUserId)).ToListAsync(ct);
            var termsByIdentity = academicTerms.ToLookup(r => (r.StudentUserId, r.StudentNumber));

            var output = new List<AcademicRiskRow>();
            foreach (var e in enrollments)
            {
                ct.ThrowIfCancellationRequested();
                RiskGrade grade;
                if (active is null) grade = new(null, gradingStatus, null, null);
                else
                {
                    try
                    {
                        // Do not infer zeros from ungraded assessments. Use the same
                        // correction-aware evidence and approved computation as My Grades.
                        grade = await ComputeRiskGradeAsync(db, active, components, items,
                            scoresByEnrollment[e.EnrollmentId].ToList(),
                            e.StudentUserId is null ? new HashSet<int>() : legacyByStudent[e.StudentUserId].ToHashSet(),
                            now, ct);
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or JsonException or ArgumentException)
                    {
                        grade = new(null, "Assessment evidence requires review", null, null);
                    }
                }

                AttendanceMonitoringRules.Summary? attendance = null;
                string attendanceStatus = policy is null ? "No assigned published policy" : "No conducted meetings";
                if (policy is not null && conducted > 0)
                {
                    try
                    {
                        attendance = AttendanceMonitoringRules.Compute(policy, meetings, byEnrollment[e.EnrollmentId]);
                        attendanceStatus = attendance.Alert;
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
                    {
                        attendanceStatus = "Attendance evidence requires review";
                    }
                }

                StudentResidencySnapshot? residencyRecord = null;
                RiskProfileSummary? profile = null;
                string number = AcademicRiskRules.NormalizeStudentNumber(e.StudentNo);
                bool identityValid = !string.IsNullOrWhiteSpace(e.StudentUserId) && number.Length > 0 &&
                    activeStudentIds.Contains(e.StudentUserId!) &&
                    numbersByAccount.GetValueOrDefault(e.StudentUserId!) == 1 &&
                    accountsByNumber.GetValueOrDefault(number) == 1;
                string profileStatus = string.IsNullOrWhiteSpace(e.StudentUserId)
                    ? "Not linked" : !identityValid ? "Identity needs review" : "Not submitted";
                if (identityValid)
                {
                    residencyByIdentity.TryGetValue((e.StudentUserId!, number), out residencyRecord);
                    if (profiles.TryGetValue((e.StudentUserId!, number), out profile))
                        profileStatus = "Submitted";
                }
                // SQLite materializes DateTime without preserving Kind; the
                // write guard validates UTC when saving. Validate dates, limits
                // and evidence here without misinterpreting a stored timestamp.
                if (residencyRecord is not null &&
                    (residencyRecord.MaximumYears is < 1 or > 50 ||
                     residencyRecord.FirstAdmissionDate == default ||
                     residencyRecord.FirstAdmissionDate >= residencyRecord.LastEligibleDate ||
                     residencyRecord.FirstAdmissionDate > residencyRecord.VerifiedOn ||
                     residencyRecord.VerifiedOn == default ||
                     string.IsNullOrWhiteSpace(residencyRecord.Program) ||
                     string.IsNullOrWhiteSpace(residencyRecord.RegistrarReference)))
                    residencyRecord = null;
                var residency = AcademicRiskRules.AssessResidency(residencyRecord, today);
                bool verified = residency != ResidencyAlert.Unverified;
                if (!verified) residencyRecord = null;

                var signals = new List<string>();
                var gaps = new List<string>();
                if (grade.Result?.IsPassing == false) signals.Add("Below approved passing scale (provisional)");
                if (grade.Overdue is > 0) signals.Add($"{grade.Overdue} past-due assessment(s) without a recorded score");
                if (attendance?.DropReview == true) signals.Add("Attendance: drop review threshold met");
                else if (attendance?.Warning == true) signals.Add("Attendance warning threshold met");
                if (residency is ResidencyAlert.Approaching or ResidencyAlert.NearDeadline or
                    ResidencyAlert.DeadlineReached or ResidencyAlert.PastDeadline)
                    signals.Add(AcademicRiskRules.ResidencyLabel(residency));
                if (grade.Result?.IsPassing is null) gaps.Add(grade.Status);
                decimal assessedWeight = grade.Result?.Components.Where(c => c.Percentage.HasValue).Sum(c => c.WeightPercent) ?? 0m;
                if (grade.Result?.OverallPercent is not null && assessedWeight < 100m)
                    gaps.Add($"Only {assessedWeight:0.##}% of component weight represented");
                if (attendance is null) gaps.Add(attendanceStatus);
                else if (attendance.Unrecorded > 0) gaps.Add($"{attendance.Unrecorded} attendance record(s) missing");
                if (policy?.ThresholdUnit == AttendanceThresholdUnit.PercentageOfScheduled)
                    gaps.Add("Verify registered term schedule for percentage-based attendance alerts");
                if (!verified) gaps.Add("Residency needs registrar verification");
                if (profileStatus != "Submitted") gaps.Add("Academic profile: " + profileStatus.ToLowerInvariant());

                var retention = BuildRetentionSummary(identityValid
                    ? termsByIdentity[(e.StudentUserId!, number)]
                    : Enumerable.Empty<StudentAcademicTermSnapshot>(), access.Offering,
                    grade.Result?.IsPassing, retentionPolicy, today);
                signals.AddRange(retention.Signals);
                gaps.AddRange(retention.Gaps);
                var risk = AcademicRiskRules.AssessRisk(grade.Result?.IsPassing, attendance?.Warning == true,
                    attendance?.DropReview == true, grade.Overdue ?? 0, residency, gaps.Count > 0);
                if (retention.AdditionalRisk.HasValue && retention.AdditionalRisk.Value > risk)
                    risk = retention.AdditionalRisk.Value;
                output.Add(new(e.EnrollmentId, e.StudentNo, e.StudentName,
                    grade.Result?.OverallPercent, grade.Result?.GradeEquivalent, grade.Result?.IsPassing, assessedWeight,
                    grade.Status, grade.Pending, grade.Overdue, attendance, attendanceStatus,
                    residency, residencyRecord?.Program, residencyRecord?.MaximumYears,
                    residencyRecord?.LastEligibleDate, residencyRecord?.VerifiedOn,
                    residencyRecord is null ? null : residencyRecord.LastEligibleDate.DayNumber - today.DayNumber,
                    profileStatus, profile, retention, risk, signals, gaps));
            }
            await transaction.CommitAsync(ct);
            return new(access.Offering, now, gradingStatus, policy, conducted, retentionPolicy,
                output.OrderByDescending(r => r.Risk).ThenBy(r => r.RemainingDays ?? int.MaxValue)
                    .ThenBy(r => r.Standing ?? decimal.MaxValue).ThenBy(r => r.StudentName).ToList());
        }

        // Only the latest self-reported profile for students enrolled in this
        // already-authorized class. The calling method additionally requires a
        // live Student role and unambiguous student number/account linkage.
        private static async Task<Dictionary<(string UserId, string Number), RiskProfileSummary>>
            ReadRiskProfileSummariesAsync(ApplicationDbContext db, int classId, CancellationToken ct)
        {
            var connection = db.Database.GetDbConnection();
            if (connection.State != ConnectionState.Open || db.Database.CurrentTransaction is null)
                throw new InvalidOperationException("A class-scoped read transaction is required.");
            await using var command = connection.CreateCommand();
            command.Transaction = db.Database.CurrentTransaction.GetDbTransaction();
            command.CommandText = """
                SELECT DISTINCT p."StudentUserId", p."StudentNumber", p."ProgramLabel",
                       p."FirstAdmissionYear", p."FirstAdmissionTerm", p."CurrentSchoolYear",
                       p."CurrentTerm", p."YearLevel", p."EnrollmentStatus", p."SubmittedAtUtc"
                FROM "StudentAcademicProfileSubmissions" p
                INNER JOIN "Enrollments" e
                    ON e."StudentUserId" = p."StudentUserId"
                   AND UPPER(TRIM(e."StudentNo")) = p."StudentNumber"
                WHERE e."ClassOfferingId" = @classId
                  AND p."Revision" = (
                      SELECT MAX(h."Revision") FROM "StudentAcademicProfileSubmissions" h
                      WHERE h."StudentUserId" = p."StudentUserId"
                        AND h."StudentNumber" = p."StudentNumber")
                """;
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@classId";
            parameter.DbType = DbType.Int32;
            parameter.Value = classId;
            command.Parameters.Add(parameter);
            var result = new Dictionary<(string UserId, string Number), RiskProfileSummary>();
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                result.Add((reader.GetString(0), reader.GetString(1)),
                    new(reader.GetString(2), reader.GetInt32(3), reader.GetString(4),
                        reader.GetInt32(5), reader.GetString(6), reader.GetInt32(7),
                        reader.GetString(8), DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(9))));
            }
            return result;
        }

        private static async Task<RiskGrade> ComputeRiskGradeAsync(ApplicationDbContext db, ActiveConfiguration active,
            IReadOnlyList<GradingComponent> components, IReadOnlyList<ComponentItem> items,
            IReadOnlyList<AssessmentScoreRecord> originals, HashSet<int> legacyItemIds,
            DateTimeOffset now, CancellationToken ct)
        {
            var configuration = active.Definition;
            var enabled = components.ToDictionary(c => c.GradingComponentId);
            var rules = configuration.Components.Where(c => c.IsEnabled).ToDictionary(c => c.ComponentType);
            // Never produce a confident standing from legacy or conflicting evidence.
            if (legacyItemIds.Count > 0 || originals.Any(s => !items.Any(i => i.ComponentItemId == s.ComponentItemId)))
                return new(null, "Assessment evidence requires review", null, null);

            var currentScores = await AssessmentScoreRecordRules.LoadCurrentScoresAsync(db, originals, ct);
            var scoresByItem = currentScores.ToDictionary(s => s.Score.ComponentItemId, s => s.Score);
            var inputs = new List<GradeComputationService.AssessmentScore>();
            int pending = 0, overdue = 0;
            foreach (var item in items)
            {
                var type = enabled[item.GradingComponentId].ComponentType;
                var rule = rules[type];
                scoresByItem.TryGetValue(item.ComponentItemId, out var score);
                bool weekly = type == ComponentType.Activity;
                bool conducted = weekly && WeeklyActivityRules.IsConducted(item.WeeklyStatus);
                bool documented = weekly && WeeklyActivityRules.IsDocumented(item.WeeklyStatus);
                bool excluded = weekly && WeeklyActivityRules.IsExcluded(item.WeeklyStatus);
                bool confirmed = item.IsMaxScoreConfirmed && item.MaxScore > 0m &&
                    item.MaxScoreConfirmedAtUtc.HasValue && !string.IsNullOrWhiteSpace(item.MaxScoreConfirmedByUserId);
                bool unusedQuiz = type == ComponentType.Quizzes && item.Kind == QuizKind.Consideration &&
                    rule.CalculationMode != GradeCalculationMode.QuizReplacement;

                // Attendance is independently monitored; this matches My Grades.
                if (type == ComponentType.Attendance || unusedQuiz)
                {
                    if (score is not null) return new(null, "Assessment evidence requires review", null, null);
                    continue;
                }
                bool visible = weekly ? documented : confirmed;
                if ((score is not null && (!visible || excluded || !confirmed)) ||
                    (conducted && string.IsNullOrWhiteSpace(item.ActivityTitle)) ||
                    (weekly && !Enum.IsDefined(item.WeeklyStatus)))
                    return new(null, "Assessment evidence requires review", null, null);

                if (!visible && score is null)
                {
                    inputs.Add(new(item.ComponentItemId, type, item.Label, 0m, null, item.Period, item.Kind,
                        weekly ? item.WeeklyStatus : WeeklyActivityStatus.Unrecorded, item.ActivityTitle));
                    continue;
                }

                var deadlines = AssessmentScoringRules.ReadDeadlineHistory(item.SubmissionDeadlineHistoryJson);
                var deadline = rule.LateSubmission.IsEnabled ? deadlines.LastOrDefault()?.DeadlineUtc : null;
                if (score is not null)
                {
                    AssessmentScoreRecordRules.Verify(score, item, rule, active.Revision.Id, deadline);
                    inputs.Add(AssessmentScoreRecordRules.ToInput(score, item, rule));
                }
                else
                {
                    inputs.Add(new(item.ComponentItemId, type, item.Label, confirmed && !excluded ? item.MaxScore : 0m,
                        null, item.Period, item.Kind, item.WeeklyStatus, item.ActivityTitle, EffectiveDeadlineUtc: deadline));
                    if (!excluded && (!weekly || conducted) && (confirmed || deadline.HasValue))
                    {
                        pending++;
                        if (deadline.HasValue && deadline.Value < now)
                            overdue++;
                    }
                }
            }
            var result = GradeComputationService.Compute(configuration, inputs);
            return new(result, result.OverallPercent.HasValue ? "Provisional standing" : "No recorded grades yet", pending, overdue);
        }
    }
}
