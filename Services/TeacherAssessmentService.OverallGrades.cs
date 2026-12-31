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
using Microsoft.Extensions.DependencyInjection;

namespace GradeProgressMonitoring.Services
{
    public sealed partial class TeacherAssessmentService
    {
        public sealed record OverallGradeComponent(ComponentType Type, string Name, decimal Weight);
        public sealed record OverallGradeRow(int EnrollmentId, string StudentNo, string StudentName,
            string Section, bool Linked, GradeComputationService.GradeResult? Grade,
            string Status)
        {
            public decimal? Standing => Grade?.OverallPercent;
            public decimal AssessedWeight => Grade?.Components.Where(x => x.Percentage.HasValue)
                .Sum(x => x.WeightPercent) ?? 0m;
            public string Remarks => Grade?.IsPassing switch
            {
                true => "Passing",
                false => "At risk / failing",
                _ => Status
            };
            public decimal? ComponentPercent(ComponentType type) =>
                Grade?.Components.FirstOrDefault(x => x.ComponentType == type)?.Percentage;
        }
        public sealed record OverallRubricRow(string Name, decimal? Score, decimal Maximum);
        public sealed record OverallAssessmentRow(ComponentType Type, string Label, string? Title,
            decimal? NetScore, decimal? Maximum, decimal? Percent, string Status,
            decimal? Earned, decimal? Deduction, int? DaysLate,
            IReadOnlyList<OverallRubricRow> Rubric, int ItemId = 0,
            string? DeadlinePh = null, string? SubmittedPh = null);
        public sealed record OverallPrintMetadata(string InstructorName, string DepartmentName, string CollegeName);
        public sealed record OverallExportData(
            IReadOnlyList<OverallAssessmentRow> Items,
            IReadOnlyDictionary<int, IReadOnlyList<OverallAssessmentRow>> StudentDetails,
            IReadOnlyList<AttendanceMeeting> Meetings,
            IReadOnlyList<AttendanceRecord> Attendance,
            AttendancePolicy? Policy, OverallPrintMetadata? PrintMetadata = null);
        public sealed record OverallGradesPageData(ClassOffering Offering, int? RevisionNumber,
            string ConfigurationStatus, DateTimeOffset AsOf,
            IReadOnlyList<OverallGradeComponent> Components, IReadOnlyList<OverallGradeRow> Students,
            int? DetailEnrollmentId, IReadOnlyList<OverallAssessmentRow> Details,
            OverallExportData? Export = null);

        // Reuse the same approved-config and evidence computation as Academic Risk;
        // Attendance and detailed score evidence are read only for workbook exports; no writes.
        public async Task<OverallGradesPageData> GetOverallGradesAsync(ClaimsPrincipal actor,
            int classId, int? detailEnrollmentId = null, CancellationToken ct = default,
            bool includeExportDetails = false)
        {
            if (actor.Identity?.IsAuthenticated != true)
                throw new UnauthorizedAccessException();
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var access = await RequireTeacherAsync(actor, classId, db, users, ct);
            var now = DateTimeOffset.UtcNow;
            var enrollments = await db.Enrollments.AsNoTracking()
                .Where(e => e.ClassOfferingId == classId)
                .OrderBy(e => e.StudentName).ThenBy(e => e.StudentNo).ToListAsync(ct);
            if (detailEnrollmentId.HasValue && !enrollments.Any(e => e.EnrollmentId == detailEnrollmentId.Value))
                throw new UnauthorizedAccessException();

            ActiveConfiguration? active = null;
            string configStatus = "No active grading configuration";
            try
            {
                active = await LoadActiveAsync(db, access, ct);
                if (active is not null) configStatus = "Approved grading configuration active";
            }
            catch (Exception ex) when (ex is InvalidOperationException or JsonException or ArgumentException)
            {
                configStatus = "Grading configuration requires review";
            }

            var components = active?.Components.Where(c => c.IsEnabled).ToList()
                ?? new List<GradingComponent>();
            var columns = active?.Definition.Components.Where(c => c.IsEnabled).Select(c =>
                new OverallGradeComponent(c.ComponentType,
                    GradingTemplateService.GetComponentDisplayName(c.ComponentType, access.Offering.ClassType),
                    c.WeightPercent)).ToList() ?? new List<OverallGradeComponent>();
            var ids = components.Select(c => c.GradingComponentId).ToList();
            var items = await db.ComponentItems.AsNoTracking()
                .Where(i => ids.Contains(i.GradingComponentId)).ToListAsync(ct);
            var itemIds = items.Select(i => i.ComponentItemId).ToList();
            var linkedIds = enrollments.Where(e => !string.IsNullOrWhiteSpace(e.StudentUserId))
                .Select(e => e.StudentUserId!).Distinct().ToList();

            var legacyScores = await db.ScoreEntries.AsNoTracking()
                .Where(s => itemIds.Contains(s.ComponentItemId) && linkedIds.Contains(s.StudentUserId))
                .Select(s => new { s.StudentUserId, s.ComponentItemId }).ToListAsync(ct);
            var legacyLab = await db.LabActivitySubmissions.AsNoTracking()
                .Where(s => itemIds.Contains(s.ComponentItemId) && linkedIds.Contains(s.StudentUserId))
                .Select(s => new { s.StudentUserId, s.ComponentItemId }).ToListAsync(ct);
            var legacy = legacyScores.Concat(legacyLab).ToLookup(s => s.StudentUserId, s => s.ComponentItemId);
            var originals = await db.AssessmentScoreRecords.AsNoTracking()
                .Where(s => s.ClassOfferingId == classId).ToListAsync(ct);
            var byEnrollment = originals.ToLookup(s => s.EnrollmentId);

            var rows = new List<OverallGradeRow>();
            var details = new List<OverallAssessmentRow>();
            var exportDetails = new Dictionary<int, IReadOnlyList<OverallAssessmentRow>>();
            var exportItems = new List<OverallAssessmentRow>();
            if (includeExportDetails && active is not null)
                exportItems = await BuildOverallDetailsAsync(db, active, components, items,
                    Array.Empty<AssessmentScoreRecord>(), ct, forExport: true);
            foreach (var e in enrollments)
            {
                ct.ThrowIfCancellationRequested();
                RiskGrade grade = new(null, configStatus, null, null);
                if (active is not null)
                {
                    try
                    {
                        var scores = byEnrollment[e.EnrollmentId].ToList();
                        grade = await ComputeRiskGradeAsync(db, active, components, items, scores,
                            e.StudentUserId is null ? new HashSet<int>() : legacy[e.StudentUserId].ToHashSet(),
                            now, ct);
                        // Details are loaded only for the selected enrollment, after
                        // the shared computation has verified all score evidence.
                        if (detailEnrollmentId == e.EnrollmentId && grade.Result is not null)
                            details = await BuildOverallDetailsAsync(db, active, components, items, scores, ct);
                        if (includeExportDetails && grade.Result is not null)
                            exportDetails[e.EnrollmentId] = await BuildOverallDetailsAsync(
                                db, active, components, items, scores, ct, forExport: true);
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or JsonException or ArgumentException)
                    {
                        grade = new(null, "Assessment evidence requires review", null, null);
                        if (detailEnrollmentId == e.EnrollmentId) details.Clear();
                        exportDetails.Remove(e.EnrollmentId);
                    }
                }
                rows.Add(new(e.EnrollmentId, e.StudentNo, e.StudentName,
                    string.IsNullOrWhiteSpace(e.Section) ? access.Offering.CourseYearSection : e.Section,
                    !string.IsNullOrWhiteSpace(e.StudentUserId), grade.Result, grade.Status));
            }
            OverallExportData? export = null;
            if (includeExportDetails)
            {
                var meetings = await db.AttendanceMeetings.AsNoTracking()
                    .Where(m => m.ClassOfferingId == classId)
                    .OrderBy(m => m.MeetingDate).ThenBy(m => m.StartTime).ThenBy(m => m.Id)
                    .ToListAsync(ct);
                var records = await db.AttendanceRecords.AsNoTracking()
                    .Where(r => r.ClassOfferingId == classId).ToListAsync(ct);
                var policy = await ReadAttendancePolicyAsync(db, classId, ct);
                var printMetadata = await db.TeacherProfiles.AsNoTracking()
                    .Where(t => t.Id == access.Offering.TeacherProfileId && t.UserId == access.UserId)
                    .Select(t => new OverallPrintMetadata(t.FullName, t.Department.Name, t.Department.College.Name))
                    .SingleOrDefaultAsync(ct);
                export = new(exportItems, exportDetails, meetings, records, policy, printMetadata);
            }
            await transaction.CommitAsync(ct);
            return new(access.Offering, active?.Revision.RevisionNumber, configStatus, now,
                columns, rows, detailEnrollmentId, details, export);
        }

        private static async Task<List<OverallAssessmentRow>> BuildOverallDetailsAsync(
            ApplicationDbContext db, ActiveConfiguration active,
            IReadOnlyList<GradingComponent> components, IReadOnlyList<ComponentItem> items,
            IReadOnlyList<AssessmentScoreRecord> originals, CancellationToken ct, bool forExport = false)
        {
            var types = components.ToDictionary(c => c.GradingComponentId, c => c.ComponentType);
            var rules = active.Definition.Components.Where(c => c.IsEnabled).ToDictionary(c => c.ComponentType);
            var current = (await AssessmentScoreRecordRules.LoadCurrentScoresAsync(db, originals, ct))
                .ToDictionary(r => r.Score.ComponentItemId, r => r.Score);
            var output = new List<OverallAssessmentRow>();
            foreach (var item in items.OrderBy(i => types[i.GradingComponentId]).ThenBy(i => i.OrderNo))
            {
                var type = types[item.GradingComponentId];
                var rule = rules[type];
                if (type == ComponentType.Attendance ||
                    (type == ComponentType.Quizzes && item.Kind == QuizKind.Consideration &&
                     rule.CalculationMode != GradeCalculationMode.QuizReplacement))
                    continue;

                bool weekly = type == ComponentType.Activity;
                bool confirmed = item.IsMaxScoreConfirmed && item.MaxScore > 0m &&
                    item.MaxScoreConfirmedAtUtc.HasValue && !string.IsNullOrWhiteSpace(item.MaxScoreConfirmedByUserId);
                if (weekly ? !WeeklyActivityRules.IsDocumented(item.WeeklyStatus) : !confirmed) continue;
                bool excluded = weekly && WeeklyActivityRules.IsExcluded(item.WeeklyStatus);
                current.TryGetValue(item.ComponentItemId, out var score);
                decimal? percent = null;
                var rubric = new List<OverallRubricRow>();
                if (score is not null)
                {
                    var deadline = rule.LateSubmission.IsEnabled
                        ? AssessmentScoringRules.ReadDeadlineHistory(item.SubmissionDeadlineHistoryJson).LastOrDefault()?.DeadlineUtc
                        : null;
                    AssessmentScoreRecordRules.Verify(score, item, rule, active.Revision.Id, deadline);
                    percent = GradeComputationService.ComputeItemPercent(
                        AssessmentScoreRecordRules.ToInput(score, item, rule), rule);
                    var evidence = AssessmentScoreRecordRules.ReadRubric(score);
                    if (evidence is not null)
                        for (int i = 0; i < rule.RubricCriteria.Count; i++)
                            rubric.Add(new(rule.RubricCriteria[i].Name, evidence[i], rule.RubricCriteria[i].MaximumPoints));
                }
                string? deadlinePh = null;
                string? submittedPh = null;
                if (forExport && !excluded)
                {
                    if (rubric.Count == 0 && rule.EntryMode == AssessmentEntryMode.Rubric)
                        rubric.AddRange(rule.RubricCriteria.Select(c =>
                            new OverallRubricRow(c.Name, null, c.MaximumPoints)));
                    if (rule.LateSubmission.IsEnabled)
                    {
                        var deadline = AssessmentScoringRules.ReadDeadlineHistory(
                            item.SubmissionDeadlineHistoryJson).LastOrDefault()?.DeadlineUtc;
                        deadlinePh = deadline?.ToOffset(TimeSpan.FromHours(8)).ToString("yyyy-MM-dd HH:mm");
                        if (score?.SubmittedAtUtc is DateTime submitted)
                            submittedPh = DateTime.SpecifyKind(submitted, DateTimeKind.Utc)
                                .AddHours(8).ToString("yyyy-MM-dd HH:mm");
                    }
                }
                output.Add(new(type, item.Label, weekly ? item.ActivityTitle : null,
                    score?.FinalRawScore, confirmed && !excluded ? item.MaxScore : null,
                    percent, excluded ? WeeklyActivityRules.DisplayName(item.WeeklyStatus) :
                        score is null ? (confirmed ? "Awaiting grade" : "Maximum not confirmed") :
                        score.Forfeited ? "Forfeited" : "Graded",
                    score?.EarnedPoints, score?.DeductionPoints, score?.DaysLate, rubric, item.ComponentItemId, deadlinePh, submittedPh));
            }
            return output;
        }
    }
}
