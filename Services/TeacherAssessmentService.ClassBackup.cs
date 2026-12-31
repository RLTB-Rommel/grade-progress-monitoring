using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GradeProgressMonitoring.Data;
using GradeProgressMonitoring.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GradeProgressMonitoring.Services
{
    public sealed partial class TeacherAssessmentService
    {
        public const int ClassBackupMaxBytes = 20 * 1024 * 1024;
        public sealed record BackupClassIdentity(int ClassId, int? TeacherProfileId,
            string SubjectCode, string SubjectTitle, string Section, string Term, string SchoolYear, string ClassType);
        public sealed record BackupStudent(int EnrollmentId, string StudentNo, string StudentName, string Section, bool Linked);
        public sealed record BackupScore(int EnrollmentId, int ItemId, AssessmentScoreRecord Score, int CorrectionNumber);
        public sealed record BackupItem(int ItemId, ComponentType Type, string ComponentName, string Label,
            string? ActivityTitle, string Status, decimal Maximum, bool Eligible, bool Open,
            ComponentGradingRule? Rule, AssessmentPeriod Period, QuizKind Kind, DateTimeOffset? Deadline);
        public sealed record BackupStudentGrade(int EnrollmentId, GradeComputationService.GradeResult? Grade, string Status);
        public sealed record BackupPayload(int FormatVersion, BackupClassIdentity Class, int? RevisionId,
            int? RevisionNumber, string? ConfigurationJson, IReadOnlyList<BackupStudent> Roster,
            IReadOnlyList<BackupItem> Items, IReadOnlyList<BackupScore> CurrentScores,
            IReadOnlyList<BackupStudentGrade> Grades, SortedDictionary<string, JsonElement> Tables,
            bool HasLegacyEvidence);
        // Digest detects accidental corruption, not authenticity. Imported bytes
        // remain untrusted and are never applied as database entities.
        public sealed record BackupEnvelope(DateTimeOffset CreatedUtc, string Digest, BackupPayload Payload);
        public sealed record BackupPackage(byte[] Bytes, string Filename, string Fingerprint, string BrowserKey, DateTimeOffset CreatedUtc, bool SnapshotOnly);
        public sealed record BackupInfo(BackupClassIdentity Class, string Fingerprint, string BrowserKey, int Students,
            int Scores, int Attendance, int Participation, bool HasLegacyEvidence);
        public sealed record RecoveryRow(int EnrollmentId, int ItemId, string Student, string Assessment, string Status, bool Eligible);
        public sealed record RecoveryPreview(BackupClassIdentity Class, DateTimeOffset CreatedUtc, int Available,
            int Existing, int Blocked, IReadOnlyList<RecoveryRow> Rows, string Digest, string PlanDigest);

        private static string BackupHash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
        private static string PayloadDigest(BackupPayload payload) => BackupHash(JsonSerializer.SerializeToUtf8Bytes(payload));
        private static string BrowserKey(BackupClassIdentity c, string userId) =>
            BackupHash(Encoding.UTF8.GetBytes(userId + "|" + c.ClassId.ToString(CultureInfo.InvariantCulture)));

        // Export only explicitly selected class-scoped mapped scalar entities.
        // No Identity users, password hashes, account links, profile/contact
        // records, other classes or navigation graphs are serialized.
        private static JsonElement BackupTable<T>(ApplicationDbContext db, IEnumerable<T> rows,
            params string[] omit) where T : class
        {
            var model = db.Model.FindEntityType(typeof(T))
                ?? throw new InvalidOperationException("Backup table is not mapped.");
            var properties = model.GetProperties().Where(p => p.PropertyInfo is not null &&
                !omit.Contains(p.Name, StringComparer.Ordinal)).OrderBy(p => p.Name).ToList();
            var values = rows.Select(row =>
            {
                var fields = new SortedDictionary<string, object?>(StringComparer.Ordinal);
                foreach (var property in properties) fields[property.Name] = property.PropertyInfo!.GetValue(row);
                return JsonSerializer.Serialize(fields);
            }).OrderBy(s => s, StringComparer.Ordinal).ToList();
            return JsonSerializer.Deserialize<JsonElement>("[" + string.Join(",", values) + "]");
        }

        private async Task<(BackupPayload Payload, string UserId)> CaptureClassBackupAsync(
            ClaimsPrincipal actor, int classId, CancellationToken ct)
        {
            if (actor.Identity?.IsAuthenticated != true) throw new UnauthorizedAccessException();
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var access = await RequireTeacherAsync(actor, classId, db, users, ct);
            var o = access.Offering;
            var identity = new BackupClassIdentity(classId, o.TeacherProfileId,
                o.SubjectCode, o.SubjectTitle, o.CourseYearSection, Convert.ToString(o.Term) ?? "", Convert.ToString(o.SchoolYear) ?? "", o.ClassType.ToString());
            var roster = await db.Enrollments.AsNoTracking().Where(e => e.ClassOfferingId == classId)
                .OrderBy(e => e.StudentName).ThenBy(e => e.StudentNo).ThenBy(e => e.EnrollmentId).ToListAsync(ct);
            var students = roster.Select(e => new BackupStudent(e.EnrollmentId, e.StudentNo, e.StudentName,
                string.IsNullOrWhiteSpace(e.Section) ? o.CourseYearSection : e.Section,
                !string.IsNullOrWhiteSpace(e.StudentUserId))).ToList();
            var allComponents = await db.GradingComponents.AsNoTracking().Where(c => c.ClassOfferingId == classId).ToListAsync(ct);
            var componentIds = allComponents.Select(c => c.GradingComponentId).ToList();
            var allItems = await db.ComponentItems.AsNoTracking().Where(i => componentIds.Contains(i.GradingComponentId)).ToListAsync(ct);
            var revisions = await db.GradingConfigurationRevisions.AsNoTracking().Where(r => r.ClassOfferingId == classId).ToListAsync(ct);
            var itemIds = allItems.Select(i => i.ComponentItemId).ToList();
            var linkedIds = roster.Where(e => !string.IsNullOrWhiteSpace(e.StudentUserId)).Select(e => e.StudentUserId!).Distinct().ToList();
            var legacy = await db.ScoreEntries.AsNoTracking().Where(s => itemIds.Contains(s.ComponentItemId) && linkedIds.Contains(s.StudentUserId))
                .Select(s => new { s.StudentUserId, s.ComponentItemId }).ToListAsync(ct);
            var labs = await db.LabActivitySubmissions.AsNoTracking().Where(s => itemIds.Contains(s.ComponentItemId) && linkedIds.Contains(s.StudentUserId))
                .Select(s => new { s.StudentUserId, s.ComponentItemId }).ToListAsync(ct);
            var legacyLookup = legacy.Concat(labs).ToLookup(s => s.StudentUserId, s => s.ComponentItemId);
            var originals = await db.AssessmentScoreRecords.AsNoTracking().Where(s => s.ClassOfferingId == classId).ToListAsync(ct);
            var originalIds = originals.Select(s => s.Id).ToList();
            var corrections = await db.AssessmentScoreCorrections.AsNoTracking()
                .Where(s => originalIds.Contains(s.AssessmentScoreRecordId)).ToListAsync(ct);
            var meetings = await db.AttendanceMeetings.AsNoTracking().Where(m => m.ClassOfferingId == classId).ToListAsync(ct);
            var facultyReports = await db.FacultyMeetingReports.AsNoTracking().Where(r => r.ClassOfferingId == classId).ToListAsync(ct);
            var attendance = await db.AttendanceRecords.AsNoTracking().Where(r => r.ClassOfferingId == classId).ToListAsync(ct);
            var attendanceIds = attendance.Select(r => r.Id).ToList();
            var attendanceHistory = await db.AttendanceCorrectionHistories.AsNoTracking()
                .Where(r => attendanceIds.Contains(r.AttendanceRecordId)).ToListAsync(ct);
            var policies = await db.ClassAttendancePolicies.AsNoTracking().Where(p => p.ClassOfferingId == classId).ToListAsync(ct);
            var policyChanges = await db.ClassAttendancePolicyChanges.AsNoTracking().Where(p => p.ClassOfferingId == classId).ToListAsync(ct);
            var policyIds = policies.Select(p => p.AttendancePolicyId).Concat(policyChanges.Select(p => p.PreviousPolicyId))
                .Concat(policyChanges.Select(p => p.NewPolicyId)).Distinct().ToList();
            var policyVersions = await db.AttendancePolicies.AsNoTracking().Where(p => policyIds.Contains(p.Id)).ToListAsync(ct);
            var participation = await db.ParticipationOpportunityEvents.AsNoTracking().Where(p => p.ClassOfferingId == classId).ToListAsync(ct);

            ActiveConfiguration? active = null;
            try { active = await LoadActiveAsync(db, access, ct); }
            catch (Exception ex) when (ex is InvalidOperationException or JsonException or ArgumentException) { }
            var componentTypes = allComponents.ToDictionary(c => c.GradingComponentId, c => c.ComponentType);
            var rules = active?.Definition.Components.Where(c => c.IsEnabled).ToDictionary(c => c.ComponentType)
                ?? new Dictionary<ComponentType, ComponentGradingRule>();
            var items = new List<BackupItem>();
            foreach (var item in allItems.OrderBy(i => componentTypes[i.GradingComponentId]).ThenBy(i => i.OrderNo).ThenBy(i => i.ComponentItemId))
            {
                var type = componentTypes[item.GradingComponentId];
                rules.TryGetValue(type, out var rule);
                bool weekly = type == ComponentType.Activity;
                bool excluded = weekly && !WeeklyActivityRules.IsConducted(item.WeeklyStatus);
                bool confirmed = HasValidConfirmation(item) && item.MaxScore > 0;
                bool eligible = rule is not null && type != ComponentType.Attendance && !excluded && confirmed &&
                    !(type == ComponentType.Quizzes && item.Kind == QuizKind.Consideration && rule.CalculationMode != GradeCalculationMode.QuizReplacement);
                DateTimeOffset? deadline = null;
                if (rule?.LateSubmission.IsEnabled == true)
                {
                    try { deadline = AssessmentScoringRules.ReadDeadlineHistory(item.SubmissionDeadlineHistoryJson).LastOrDefault()?.DeadlineUtc; }
                    catch (InvalidOperationException) { eligible = false; }
                    if (!deadline.HasValue) eligible = false;
                }
                if (rule?.EntryMode == AssessmentEntryMode.Rubric && AssessmentScoringRules.RequiredMaximum(rule) != item.MaxScore)
                    eligible = false;
                string status = weekly && excluded ? WeeklyActivityRules.DisplayName(item.WeeklyStatus) :
                    type == ComponentType.Attendance ? "Attendance module only" :
                    eligible ? "Confirmed" : "Not eligible / setup pending";
                items.Add(new(item.ComponentItemId, type, GradingTemplateService.GetComponentDisplayName(type, o.ClassType),
                    item.Label, item.ActivityTitle, status, item.MaxScore, eligible,
                    item.IsOpenForEncoding && !item.IsLocked && !item.IsApproved, rule, item.Period, item.Kind, deadline));
            }
            var current = new List<BackupScore>();
            var grades = new List<BackupStudentGrade>();
            if (roster.Count > 2000 || originals.Count > 30000) throw new InvalidOperationException("This class exceeds supported backup limits.");
            var scoresByStudent = originals.ToLookup(s => s.EnrollmentId);
            var now = DateTimeOffset.UtcNow;
            foreach (var e in roster)
            {
                var records = scoresByStudent[e.EnrollmentId].ToList();
                RiskGrade grade = new(null, "No valid active grading revision", null, null);
                if (active is not null)
                {
                    try
                    {
                        grade = await ComputeRiskGradeAsync(db, active, active.Components.Where(c => c.IsEnabled).ToList(),
                            allItems.Where(i => active.Components.Any(c => c.IsEnabled && c.GradingComponentId == i.GradingComponentId)).ToList(),
                            records, e.StudentUserId is null ? new HashSet<int>() : legacyLookup[e.StudentUserId].ToHashSet(), now, ct);
                        if (grade.Result is not null)
                        {
                            var latest = await AssessmentScoreRecordRules.LoadCurrentScoresAsync(db, records, ct);
                            current.AddRange(latest.Select(s => new BackupScore(e.EnrollmentId, s.Score.ComponentItemId, s.Score, s.CorrectionNumber)));
                        }
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or JsonException or ArgumentException)
                    {
                        grade = new(null, "Assessment evidence requires review", null, null);
                    }
                }
                grades.Add(new(e.EnrollmentId, grade.Result, grade.Status));
            }
            var tables = new SortedDictionary<string, JsonElement>(StringComparer.Ordinal)
            {
                ["ClassOffering"] = BackupTable(db, new[] { o }),
                ["GradingComponents"] = BackupTable(db, allComponents),
                ["ComponentItems"] = BackupTable(db, allItems),
                ["GradingConfigurationRevisions"] = BackupTable(db, revisions),
                ["AssessmentScoreRecords"] = BackupTable(db, originals),
                ["AssessmentScoreCorrections"] = BackupTable(db, corrections),
                ["AttendanceMeetings"] = BackupTable(db, meetings),
                ["FacultyMeetingReports"] = BackupTable(db, facultyReports),
                ["AttendanceRecords"] = BackupTable(db, attendance),
                ["AttendanceCorrectionHistories"] = BackupTable(db, attendanceHistory),
                ["ClassAttendancePolicies"] = BackupTable(db, policies),
                ["ClassAttendancePolicyChanges"] = BackupTable(db, policyChanges),
                ["AttendancePolicies"] = BackupTable(db, policyVersions),
                ["ParticipationOpportunityEvents"] = BackupTable(db, participation)
            };
            // The roster carries only academic identifiers and linked/not-linked,
            // never account identifiers. Legacy data is flagged (not converted).
            var result = new BackupPayload(1, identity, active?.Revision.Id, active?.Revision.RevisionNumber,
                active?.Revision.ConfigurationJson, students, items, current.OrderBy(s => s.EnrollmentId).ThenBy(s => s.ItemId).ToList(),
                grades, tables, legacy.Count > 0 || labs.Count > 0);
            await transaction.CommitAsync(ct);
            return (result, access.UserId);
        }

        public async Task<BackupInfo> GetClassBackupInfoAsync(ClaimsPrincipal actor, int classId, CancellationToken ct = default)
        {
            var (p, user) = await CaptureClassBackupAsync(actor, classId, ct);
            return new(p.Class, PayloadDigest(p), BrowserKey(p.Class, user), p.Roster.Count,
                p.Tables["AssessmentScoreRecords"].GetArrayLength(), p.Tables["AttendanceRecords"].GetArrayLength(),
                p.Tables["ParticipationOpportunityEvents"].GetArrayLength(), p.HasLegacyEvidence);
        }

        public async Task<BackupPackage> DownloadClassBackupAsync(ClaimsPrincipal actor, int classId, CancellationToken ct = default)
        {
            var (payload, user) = await CaptureClassBackupAsync(actor, classId, ct);
            var now = DateTimeOffset.UtcNow;
            string hash = PayloadDigest(payload);
            byte[] json = JsonSerializer.SerializeToUtf8Bytes(new BackupEnvelope(now, hash, payload));
            if (json.Length > ClassBackupMaxBytes) throw new InvalidOperationException("This class exceeds the supported recovery-file size.");
            byte[] workbook;
            bool snapshotOnly = false;
            try { workbook = ClassBackupWorkbook.Build(payload); }
            catch (InvalidOperationException)
            {
                snapshotOnly = true;
                workbook = ClassBackupWorkbook.BuildSnapshotOnly(payload);
            }
            using var stream = new MemoryStream();
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
            {
                void Add(string name, byte[] bytes)
                {
                    using var entry = archive.CreateEntry(name).Open(); entry.Write(bytes);
                }
                Add("Gradebook.xlsx", workbook);
                Add("Class-" + classId.ToString(CultureInfo.InvariantCulture) + ".gpmsbackup", json);
                Add("READ-ME.txt", Encoding.UTF8.GetBytes((snapshotOnly ? "NOTICE: Offline formulas unavailable; workbook is a recorded-grade snapshot only. " : "") + "Confidential class records. Store securely. Gradebook.xlsx is an offline workbook; the recovery file is a snapshot, not a database. Do not edit it. Live recovery only re-enters eligible missing scores in the same approved class. Newer scores and approvals are never overwritten. Attendance and participation are reference sheets, not numeric scores. Legacy evidence, if flagged, requires separate review. No account credentials are included."));
            }
            string code = new string(payload.Class.SubjectCode.Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_').Take(32).ToArray());
            return new(stream.ToArray(), $"GPMS-{code}-Class-{classId}-{now.ToOffset(TimeSpan.FromHours(8)):yyyyMMdd-HHmmss}.zip",
                hash, BrowserKey(payload.Class, user), now, snapshotOnly);
        }

        private static BackupEnvelope ReadBackupEnvelope(byte[] bytes)
        {
            if (bytes.Length == 0 || bytes.Length > ClassBackupMaxBytes) throw new InvalidOperationException("Choose a supported .gpmsbackup file.");
            try
            {
                var envelope = JsonSerializer.Deserialize<BackupEnvelope>(bytes, new JsonSerializerOptions { MaxDepth = 50 })
                    ?? throw new InvalidOperationException("Invalid recovery file.");
                if (envelope.Payload is null || envelope.Payload.FormatVersion != 1 ||
                    envelope.Payload.Class is null || envelope.Payload.Roster is null ||
                    envelope.Payload.CurrentScores is null || envelope.Payload.Items is null ||
                    envelope.Payload.Grades is null || envelope.Payload.Tables is null ||
                    envelope.Payload.CurrentScores.Count > 30000 ||
                    envelope.Payload.Roster.Count > 2000 ||
                    envelope.Digest != PayloadDigest(envelope.Payload))
                    throw new InvalidOperationException("Recovery file is invalid, altered or unsupported.");
                return envelope;
            }
            catch (JsonException) { throw new InvalidOperationException("Invalid recovery file. Extract the .gpmsbackup from the downloaded ZIP."); }
        }

        public async Task<RecoveryPreview> PreviewClassRecoveryAsync(ClaimsPrincipal actor, int classId, byte[] recoveryFile,
            CancellationToken ct = default)
        {
            var envelope = ReadBackupEnvelope(recoveryFile);
            var result = await ProcessClassRecoveryAsync(actor, classId, envelope, false, null, null, ct);
            return result.Preview;
        }

        public async Task<int> RecoverMissingClassScoresAsync(ClaimsPrincipal actor, int classId, byte[] recoveryFile,
            string expectedDigest, string expectedPlan, CancellationToken ct = default)
        {
            var envelope = ReadBackupEnvelope(recoveryFile);
            if (envelope.Digest != expectedDigest) throw new InvalidOperationException("Preview this exact file again before recovery.");
            var result = await ProcessClassRecoveryAsync(actor, classId, envelope, true, expectedDigest, expectedPlan, ct);
            return result.Saved;
        }

        // Only new first-score evidence can be saved; no imported IDs, actors,
        // history, configuration or account links are written. All candidates
        // are rechecked under a serializable transaction at confirmation.
        private async Task<(RecoveryPreview Preview, int Saved)> ProcessClassRecoveryAsync(
            ClaimsPrincipal actor, int classId, BackupEnvelope envelope, bool commit, string? expectedDigest, string? expectedPlan, CancellationToken ct)
        {
            if (actor.Identity?.IsAuthenticated != true) throw new UnauthorizedAccessException();
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var access = await RequireTeacherAsync(actor, classId, db, users, ct);
            var o = access.Offering;
            var p = envelope.Payload;
            var identity = new BackupClassIdentity(classId, o.TeacherProfileId, o.SubjectCode, o.SubjectTitle,
                o.CourseYearSection, Convert.ToString(o.Term) ?? "", Convert.ToString(o.SchoolYear) ?? "", o.ClassType.ToString());
            if (p.Class != identity) throw new InvalidOperationException("This file is not for this exact class offering and teacher.");
            var active = await LoadActiveAsync(db, access, ct);
            if (p.HasLegacyEvidence || active is null || p.RevisionId != active.Revision.Id ||
                !string.Equals(p.ConfigurationJson, active.Revision.ConfigurationJson, StringComparison.Ordinal))
                throw new InvalidOperationException("The approved revision differs or legacy evidence exists. Keep the offline workbook; live score recovery requires matching approved rules.");
            if (p.Roster.Any(s => s is null) || p.CurrentScores.Any(s => s is null || s.Score is null) ||
                p.Roster.GroupBy(s => s.EnrollmentId).Any(g => g.Count() != 1) ||
                p.CurrentScores.GroupBy(s => (s.EnrollmentId, s.ItemId)).Any(g => g.Count() != 1))
                throw new InvalidOperationException("The file contains duplicate or invalid records.");

            var roster = await db.Enrollments.AsNoTracking().Where(e => e.ClassOfferingId == classId).ToDictionaryAsync(e => e.EnrollmentId, ct);
            var sourceRoster = p.Roster.ToDictionary(s => s.EnrollmentId);
            var existing = await db.AssessmentScoreRecords.AsNoTracking().Where(s => s.ClassOfferingId == classId).ToListAsync(ct);
            var existingKeys = existing.Select(s => (s.EnrollmentId, s.ComponentItemId)).ToHashSet();
            var rows = new List<RecoveryRow>();
            var proposed = new List<AssessmentScoreRecord>();
            var now = DateTimeOffset.UtcNow;
            int preserved = 0;
            foreach (var group in p.CurrentScores.GroupBy(s => s.ItemId))
            {
                EncodingContext? ctx = null;
                try { ctx = await RequireEncodingContextAsync(actor, classId, group.Key, db, users, ct); }
                catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or ArgumentException or JsonException) { }
                foreach (var candidate in group)
                {
                    var source = candidate.Score;
                    sourceRoster.TryGetValue(candidate.EnrollmentId, out var student);
                    string name = student?.StudentName ?? "Unknown";
                    string label = ctx?.Item.Label ?? $"Assessment {candidate.ItemId}";
                    string status;
                    bool eligible = false;
                    if (existingKeys.Contains((candidate.EnrollmentId, candidate.ItemId)))
                    {
                        status = "Existing online score preserved (may be newer)"; preserved++;
                    }
                    else if (ctx is null || ctx.WriteRestriction is not null || student is null ||
                        !roster.TryGetValue(candidate.EnrollmentId, out var e) || e.StudentNo != student.StudentNo ||
                        source.ClassOfferingId != classId || source.EnrollmentId != candidate.EnrollmentId ||
                        source.ComponentItemId != candidate.ItemId || source.GradingConfigurationRevisionId != active.Revision.Id)
                        status = "Blocked: roster, assessment or encoding restrictions";
                    else
                    {
                        try
                        {
                            // Validate archived inputs and deductions under the current
                            // exact rule/deadline; then create fresh authorized evidence.
                            AssessmentScoreRecordRules.Verify(source, ctx.Item, ctx.Rule, active.Revision.Id, ctx.DeadlineUtc);
                            var input = new FirstScoreInput(e.EnrollmentId, e.StudentNo, source.DirectScore,
                                AssessmentScoreRecordRules.ReadRubric(source), AssessmentScoreRecordRules.AsUtcOffset(source.SubmittedAtUtc));
                            var record = BuildScore(ctx, input, now);
                            var archivedItem = p.Items.SingleOrDefault(i => i.ItemId == candidate.ItemId);
                            if (archivedItem is null || !archivedItem.Eligible || archivedItem.Label != ctx.Item.Label ||
                                archivedItem.ActivityTitle != ctx.Item.ActivityTitle || archivedItem.Maximum != ctx.Item.MaxScore ||
                                archivedItem.Period != ctx.Item.Period || archivedItem.Kind != ctx.Item.Kind ||
                                archivedItem.Deadline != ctx.DeadlineUtc ||
                                record.FinalRawScore != source.FinalRawScore)
                                throw new InvalidOperationException("The assessment setup differs.");
                            proposed.Add(record); eligible = true; status = "Missing score — eligible for recovery";
                        }
                        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or JsonException)
                        { status = "Blocked: stored score or current assessment setup requires review"; }
                    }
                    rows.Add(new(candidate.EnrollmentId, candidate.ItemId, name, label, status, eligible));
                }
            }
            string plan = BackupHash(JsonSerializer.SerializeToUtf8Bytes(rows.OrderBy(r => r.EnrollmentId).ThenBy(r => r.ItemId)
                .Select(r => new { r.EnrollmentId, r.ItemId, r.Eligible, r.Status })));
            var preview = new RecoveryPreview(identity, envelope.CreatedUtc, proposed.Count, preserved,
                rows.Count - proposed.Count - preserved, rows, envelope.Digest, plan);
            if (commit)
            {
                if (expectedDigest != envelope.Digest || expectedPlan != plan) throw new InvalidOperationException("The class changed since preview. Preview the recovery file again.");
                foreach (var record in proposed) { db.AuthorizeFirstAssessmentScore(record); db.AssessmentScoreRecords.Add(record); }
                await db.SaveChangesAsync(ct);
            }
            await transaction.CommitAsync(ct);
            if (commit)
                scope.ServiceProvider.GetService<Microsoft.Extensions.Logging.ILogger<TeacherAssessmentService>>()?.LogInformation("Class backup recovery: {ClassId}, {Count} fresh first-score records, source {Digest}",
                        classId, proposed.Count, envelope.Digest);
            return (preview, commit ? proposed.Count : 0);
        }
    }
}
