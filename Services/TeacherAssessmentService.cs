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
        private readonly IServiceScopeFactory _scopeFactory;

        // Input-validation ceiling, not an institutional grading rule.
        public const decimal MaximumSupportedScore = 1000000m;

        public TeacherAssessmentService(IServiceScopeFactory scopeFactory)
        {
            _scopeFactory = scopeFactory;
        }

        public sealed record AssessmentState(
            string Label,
            int OrderNo,
            AssessmentPeriod Period,
            QuizKind Kind,
            decimal MaxScore,
            bool IsMaxScoreConfirmed,
            string? ConfirmedByUserId,
            DateTime? ConfirmedAtUtc,
            bool IsOpenForEncoding,
            bool IsLocked,
            bool IsApproved,
            WeeklyActivityStatus WeeklyStatus,
            string? ActivityTitle,
            string? ActivityRemarks,
            string? ActivityRecordedByUserId,
            DateTime? ActivityRecordedAtUtc,
            string? SubmissionDeadlineHistoryJson);

        public sealed record AssessmentRow(
            int ItemId,
            ComponentType ComponentType,
            string Label,
            int OrderNo,
            AssessmentPeriod Period,
            QuizKind Kind,
            AssessmentState State,
            bool HasEvidence,
            string? Restriction,
            AssessmentEntryMode EntryMode,
            decimal? RubricMaximum,
            bool LatePolicyEnabled,
            IReadOnlyList<AssessmentDeadlineRecord> DeadlineHistory)
        {
            public AssessmentDeadlineRecord? CurrentDeadline => DeadlineHistory.LastOrDefault();

            public bool CanSetDeadline => IsEditable && LatePolicyEnabled && !HasEvidence;

            public bool IsEditable =>
                Restriction is null && !State.IsLocked && !State.IsApproved;

            public bool CanRecordWeek => ComponentType == global::GradeProgressMonitoring.Models.ComponentType.Activity &&
                OrderNo >= 1 && OrderNo <= 18 && !State.IsLocked &&
                !State.IsApproved && !HasEvidence;

            public bool CanConfirmMaximum => IsEditable && !HasEvidence;

            public bool CanOpen => IsEditable &&
                (!LatePolicyEnabled || CurrentDeadline is not null) &&
                (!RubricMaximum.HasValue || State.MaxScore == RubricMaximum.Value) &&
                State.IsMaxScoreConfirmed &&
                !string.IsNullOrWhiteSpace(State.ConfirmedByUserId) &&
                State.ConfirmedAtUtc.HasValue &&
                State.MaxScore > 0m &&
                State.MaxScore <= MaximumSupportedScore &&
                decimal.Round(State.MaxScore, 2) == State.MaxScore &&
                !State.IsOpenForEncoding;

            public bool CanClose => State.IsOpenForEncoding;
        }

        public sealed record ComponentSummary(
            ComponentType ComponentType, decimal WeightPercent,
            AssessmentEntryMode EntryMode,
            IReadOnlyList<AssessmentRubricCriterion> RubricCriteria,
            LateSubmissionPolicy LateSubmission);

        public sealed record AssessmentPageData(
            ClassOffering Offering,
            int? ActiveRevisionId,
            int? ActiveRevisionNumber,
            DateTime? ActiveRevisionUpdatedAtUtc,
            IReadOnlyList<ComponentSummary> EnabledComponents,
            IReadOnlyList<AssessmentRow> Items)
        {
            public bool HasActiveConfiguration => ActiveRevisionId.HasValue;
        }

        private sealed record TeacherAccess(
            string UserId, int DepartmentId, ClassOffering Offering);

        private sealed record ActiveConfiguration(
            GradingConfigurationRevision Revision,
            GradingConfigurationDefinition Definition,
            List<GradingComponent> Components);

        public async Task<AssessmentPageData> LoadAsync(
            ClaimsPrincipal actor,
            int classOfferingId,
            CancellationToken cancellationToken = default)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            var access = await RequireTeacherAsync(
                actor, classOfferingId, db, users, cancellationToken);

            var active = await LoadActiveAsync(db, access, cancellationToken);
            if (active is null)
                return new AssessmentPageData(access.Offering, null, null, null,
                    Array.Empty<ComponentSummary>(), Array.Empty<AssessmentRow>());

            var components = active.Definition.Components
                .Where(c => c.IsEnabled)
                .OrderBy(c => c.ComponentType)
                .Select(c => new ComponentSummary(c.ComponentType, c.WeightPercent,
                    c.EntryMode, c.RubricCriteria, c.LateSubmission))
                .ToList();

            var componentIds = active.Components
                .Where(c => c.IsEnabled)
                .Select(c => c.GradingComponentId).ToList();

            var items = await db.ComponentItems.AsNoTracking()
                .Where(i => componentIds.Contains(i.GradingComponentId))
                .OrderBy(i => i.GradingComponentId).ThenBy(i => i.OrderNo)
                .ThenBy(i => i.ComponentItemId)
                .ToListAsync(cancellationToken);

            var itemIds = items.Select(i => i.ComponentItemId).ToList();

            // Count every persisted row as evidence, including zero and blank
            // scores, and also laboratory activity submissions.
            var scoreIds = await db.ScoreEntries.AsNoTracking()
                .Where(s => itemIds.Contains(s.ComponentItemId))
                .Select(s => s.ComponentItemId).Distinct()
                .ToListAsync(cancellationToken);

            var labIds = await db.LabActivitySubmissions.AsNoTracking()
                .Where(s => itemIds.Contains(s.ComponentItemId))
                .Select(s => s.ComponentItemId).Distinct()
                .ToListAsync(cancellationToken);

            var evidence = new HashSet<int>(scoreIds);
            evidence.UnionWith(labIds);
            var v2Ids = await db.AssessmentScoreRecords.AsNoTracking()
                .Where(s => itemIds.Contains(s.ComponentItemId))
                .Select(s => s.ComponentItemId).Distinct().ToListAsync(cancellationToken);
            evidence.UnionWith(v2Ids);
            var componentMap = active.Components.ToDictionary(c => c.GradingComponentId);
            var rules = active.Definition.Components.ToDictionary(c => c.ComponentType);

            var rows = items.Select(item =>
            {
                var type = componentMap[item.GradingComponentId].ComponentType;
                return new AssessmentRow(item.ComponentItemId, type, item.Label,
                    item.OrderNo, item.Period, item.Kind, ReadState(item),
                    evidence.Contains(item.ComponentItemId),
                    RestrictionFor(item, rules[type]), rules[type].EntryMode,
                    AssessmentScoringRules.RequiredMaximum(rules[type]),
                    rules[type].LateSubmission.IsEnabled,
                    AssessmentScoringRules.ReadDeadlineHistory(item.SubmissionDeadlineHistoryJson));
            }).ToList();

            return new AssessmentPageData(access.Offering,
                active.Revision.Id, active.Revision.RevisionNumber,
                active.Revision.UpdatedAtUtc, components, rows);
        }

        public Task RecordWeeklyActivityAsync(
            ClaimsPrincipal actor,
            int classOfferingId,
            int activeRevisionId,
            DateTime? activeRevisionUpdatedAtUtc,
            int itemId,
            AssessmentState expected,
            WeeklyActivityStatus status,
            string? title,
            string? remarks,
            CancellationToken cancellationToken = default)
        {
            title = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
            remarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
            WeeklyActivityRules.Validate(status, title, remarks);

            return RunWriteAsync(actor, classOfferingId, activeRevisionId,
                activeRevisionUpdatedAtUtc, itemId, expected,
                async (db, access, active, item, rule) =>
                {
                    if (rule.ComponentType != ComponentType.Activity ||
                        item.OrderNo < 1 || item.OrderNo > 18)
                        throw new InvalidOperationException("Only weekly activities can be documented here.");

                    if (item.IsLocked || item.IsApproved ||
                        await HasEvidenceAsync(db, itemId, cancellationToken))
                        throw new InvalidOperationException(
                            "A finalized week or a week with student records requires audited correction.");

                    if (item.WeeklyStatus == status && item.ActivityTitle == title &&
                        item.ActivityRemarks == remarks)
                        return;

                    // A changed title/status may represent a different assessment.
                    // Require fresh maximum confirmation. No score rows are altered.
                    if (item.WeeklyStatus != status || item.ActivityTitle != title)
                    {
                        item.IsOpenForEncoding = false;
                        item.IsMaxScoreConfirmed = false;
                        item.MaxScoreConfirmedByUserId = null;
                        item.MaxScoreConfirmedAtUtc = null;
                    }

                    item.WeeklyStatus = status;
                    item.ActivityTitle = title;
                    item.ActivityRemarks = remarks;
                    item.ActivityRecordedByUserId = access.UserId;
                    item.ActivityRecordedAtUtc = DateTime.UtcNow;
                }, cancellationToken);
        }

        public Task RecordDeadlineAsync(
            ClaimsPrincipal actor,
            int classOfferingId,
            int activeRevisionId,
            DateTime? activeRevisionUpdatedAtUtc,
            int itemId,
            AssessmentState expected,
            DateTimeOffset deadline,
            string? reason,
            CancellationToken cancellationToken = default)
        {
            deadline = deadline.ToUniversalTime();
            if (deadline == default)
                throw new InvalidOperationException("Enter a valid deadline.");

            return RunWriteAsync(actor, classOfferingId, activeRevisionId,
                activeRevisionUpdatedAtUtc, itemId, expected,
                async (db, access, active, item, rule) =>
                {
                    RequireEditable(item, rule);

                    if (!rule.LateSubmission.IsEnabled)
                        throw new InvalidOperationException("The approved component has no late-submission policy.");

                    if (await HasEvidenceAsync(db, itemId, cancellationToken))
                        throw new InvalidOperationException(
                            "Deadline changes after any student evidence require the audited correction workflow.");

                    var history = AssessmentScoringRules
                        .ReadDeadlineHistory(item.SubmissionDeadlineHistoryJson).ToList();

                    var note = reason?.Trim();
                    if (history.Count == 0 && string.IsNullOrWhiteSpace(note))
                        note = "Original deadline recorded by teacher.";

                    if (string.IsNullOrWhiteSpace(note) || note.Length > 1000)
                        throw new InvalidOperationException("Enter a justification of 1 to 1000 characters for the extension.");

                    if (history.Count > 0 && deadline <= history[^1].DeadlineUtc)
                        throw new InvalidOperationException("A class-wide extension must be later than the current deadline.");

                    history.Add(new AssessmentDeadlineRecord(deadline,
                        DateTimeOffset.UtcNow, access.UserId, active.Revision.Id, note));

                    var snapshot = JsonSerializer.Serialize(history);
                    AssessmentScoringRules.ValidateDeadlineAppend(item.SubmissionDeadlineHistoryJson, snapshot);
                    item.SubmissionDeadlineHistoryJson = snapshot;

                    // A deadline or extension must be saved before opening
                    // future encoding. Do not change any existing scores.
                    item.IsOpenForEncoding = false;
                }, cancellationToken);
        }

        public Task ConfirmMaximumAsync(
            ClaimsPrincipal actor,
            int classOfferingId,
            int activeRevisionId,
            DateTime? activeRevisionUpdatedAtUtc,
            int itemId,
            AssessmentState expected,
            decimal maximumScore,
            CancellationToken cancellationToken = default)
        {
            ValidateMaximum(maximumScore);

            return RunWriteAsync(actor, classOfferingId, activeRevisionId,
                activeRevisionUpdatedAtUtc, itemId, expected,
                async (db, access, active, item, rule) =>
                {
                    RequireEditable(item, rule);

                    if (await HasEvidenceAsync(db, itemId, cancellationToken))
                        throw new InvalidOperationException(
                            "This assessment has student records. Its maximum score " +
                            "cannot be changed or newly confirmed outside the audited correction workflow.");

                    var requiredMaximum = AssessmentScoringRules.RequiredMaximum(rule);
                    if (requiredMaximum.HasValue && maximumScore != requiredMaximum.Value)
                        throw new InvalidOperationException(
                            $"Maximum score must equal the approved rubric total ({requiredMaximum.Value:0.##}).");

                    if (item.IsMaxScoreConfirmed &&
                        item.MaxScore == maximumScore &&
                        HasValidConfirmation(item))
                        return;

                    // Record an explicit confirmation even for a real maximum
                    // of 100. A placeholder never counts as confirmation.
                    item.MaxScore = maximumScore;
                    item.IsMaxScoreConfirmed = true;
                    item.MaxScoreConfirmedByUserId = access.UserId;
                    item.MaxScoreConfirmedAtUtc = DateTime.UtcNow;

                    // A confirmed or corrected maximum does not automatically
                    // open encoding. Require a separate opening action.
                    item.IsOpenForEncoding = false;
                }, cancellationToken);
        }

        public Task SetEncodingStateAsync(
            ClaimsPrincipal actor,
            int classOfferingId,
            int activeRevisionId,
            DateTime? activeRevisionUpdatedAtUtc,
            int itemId,
            AssessmentState expected,
            bool open,
            CancellationToken cancellationToken = default)
        {
            return RunWriteAsync(actor, classOfferingId, activeRevisionId,
                activeRevisionUpdatedAtUtc, itemId, expected,
                (db, access, active, item, rule) =>
                {
                    // Closing is safe even if an item is no longer eligible.
                    // Opening is permitted only for valid, confirmed, unlocked
                    // assessments under the currently active approved rules.
                    if (open)
                    {
                        RequireEditable(item, rule);

                        if (!HasValidConfirmation(item))
                            throw new InvalidOperationException(
                                "Confirm the actual maximum score before opening encoding.");

                        ValidateMaximum(item.MaxScore);

                        var requiredMaximum = AssessmentScoringRules.RequiredMaximum(rule);
                        if (requiredMaximum.HasValue && item.MaxScore != requiredMaximum.Value)
                            throw new InvalidOperationException("Reconfirm the maximum using the approved rubric total.");

                        if (rule.LateSubmission.IsEnabled &&
                            AssessmentScoringRules.ReadDeadlineHistory(item.SubmissionDeadlineHistoryJson).Count == 0)
                            throw new InvalidOperationException("Record the submission deadline before opening encoding.");
                    }

                    item.IsOpenForEncoding = open;
                    return Task.CompletedTask;
                }, cancellationToken);
        }

        private async Task RunWriteAsync(
            ClaimsPrincipal actor,
            int classOfferingId,
            int activeRevisionId,
            DateTime? activeRevisionUpdatedAtUtc,
            int itemId,
            AssessmentState expected,
            Func<ApplicationDbContext, TeacherAccess, ActiveConfiguration,
                 ComponentItem, ComponentGradingRule, Task> action,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(expected);

            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            // Fresh authorization and revision/assessment checks happen inside
            // the transaction, not just when the page was loaded.
            var access = await RequireTeacherAsync(
                actor, classOfferingId, db, users, cancellationToken);

            var active = await LoadActiveAsync(db, access, cancellationToken);
            if (active is null || active.Revision.Id != activeRevisionId ||
                active.Revision.UpdatedAtUtc != activeRevisionUpdatedAtUtc)
                throw new InvalidOperationException(
                    "The active configuration changed or is unavailable. Refresh the page.");

            var item = await db.ComponentItems
                .Include(i => i.GradingComponent)
                .SingleOrDefaultAsync(i =>
                    i.ComponentItemId == itemId &&
                    i.GradingComponent != null &&
                    i.GradingComponent.ClassOfferingId == classOfferingId,
                    cancellationToken);

            if (item?.GradingComponent is null)
                throw new UnauthorizedAccessException(
                    "The assessment is not available for this class.");

            var rule = active.Definition.Components.SingleOrDefault(r =>
                r.ComponentType == item.GradingComponent.ComponentType);

            if (rule is null || !rule.IsEnabled || !item.GradingComponent.IsEnabled)
                throw new InvalidOperationException(
                    "The assessment is not part of the active enabled configuration.");

            if (ReadState(item) != expected)
                throw new InvalidOperationException(
                    "This assessment has changed. Refresh its saved state before trying again.");

            await action(db, access, active, item, rule);

            // The DbContext recognizes this one assessment's setup change.
            // Older Admin/Scorer pages cannot directly confirm or open items.
            db.AuthorizeAssessmentSetup(item.ComponentItemId);

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                throw new InvalidOperationException(
                    "Another operation changed the assessment. Refresh and try again.", ex);
            }
        }

        private static async Task<ActiveConfiguration?> LoadActiveAsync(
            ApplicationDbContext db,
            TeacherAccess access,
            CancellationToken cancellationToken)
        {
            int classId = access.Offering.ClassOfferingId;
            var revision = await db.GradingConfigurationRevisions.AsNoTracking()
                .SingleOrDefaultAsync(r => r.ClassOfferingId == classId &&
                    r.Status == GradingConfigurationStatus.Locked, cancellationToken);

            if (revision is null)
                return null;

            if (revision.DepartmentId != access.DepartmentId ||
                !revision.ActivatedAtUtc.HasValue ||
                !revision.LockedAtUtc.HasValue ||
                !revision.PresentedAtUtc.HasValue ||
                !revision.PresentationRecordedAtUtc.HasValue ||
                !revision.ResponsibilityAcknowledged)
                throw new InvalidOperationException(
                    "The active configuration requires administrative review.");

            var definition = JsonSerializer.Deserialize<GradingConfigurationDefinition>(
                revision.ConfigurationJson);

            GradingConfigurationRules.ValidateOrThrow(definition);

            var components = await db.GradingComponents.AsNoTracking()
                .Where(c => c.ClassOfferingId == classId).ToListAsync(cancellationToken);

            if (components.GroupBy(c => c.ComponentType).Any(g => g.Count() != 1))
                throw new InvalidOperationException(
                    "Duplicate grading components require review.");

            foreach (var rule in definition!.Components)
            {
                var actual = components.SingleOrDefault(c =>
                    c.ComponentType == rule.ComponentType);

                if (rule.IsEnabled && (actual is null || !actual.IsEnabled ||
                        actual.WeightPercent != rule.WeightPercent))
                    throw new InvalidOperationException(
                        "Materialized grading components do not match the approved active configuration.");

                if (!rule.IsEnabled && actual is not null &&
                    (actual.IsEnabled || actual.WeightPercent != 0m))
                    throw new InvalidOperationException(
                        "A disabled approved component is inconsistent with the saved class.");
            }

            if (components.Any(c => c.IsEnabled &&
                    !definition.Components.Any(r => r.ComponentType == c.ComponentType && r.IsEnabled)))
                throw new InvalidOperationException(
                    "An unapproved enabled component was found. Contact the administrator.");

            return new ActiveConfiguration(revision, definition, components);
        }

        private static string? RestrictionFor(
            ComponentItem item, ComponentGradingRule rule)
        {
            if (rule.ComponentType == ComponentType.Attendance)
                return "Attendance is maintained through the attendance module, not manual assessment scores.";

            if (rule.ComponentType == ComponentType.Activity &&
                (!WeeklyActivityRules.IsConducted(item.WeeklyStatus) ||
                 string.IsNullOrWhiteSpace(item.ActivityTitle)))
                return item.WeeklyStatus == WeeklyActivityStatus.Unrecorded
                    ? "Record the actual weekly activity before confirming its maximum."
                    : "This week is not eligible for scoring.";

            if (!Enum.IsDefined(item.Period) || !Enum.IsDefined(item.Kind))
                return "Invalid assessment classification; authorized review is required.";

            if (rule.ComponentType == ComponentType.Quizzes)
            {
                if (item.Kind == QuizKind.Consideration &&
                    rule.CalculationMode != GradeCalculationMode.QuizReplacement)
                    return "Consideration quizzes are not enabled by the active grading rules.";

                if (rule.CalculationMode == GradeCalculationMode.QuizReplacement &&
                    (item.Period == AssessmentPeriod.None || item.Kind == QuizKind.None))
                    return "This quiz needs a valid period and quiz classification.";
            }

            if (rule.CalculationMode == GradeCalculationMode.WeightedExamPeriods &&
                item.Period == AssessmentPeriod.None)
                return "This examination needs a valid assessment period.";

            return null;
        }

        private static void RequireEditable(
            ComponentItem item, ComponentGradingRule rule)
        {
            var restriction = RestrictionFor(item, rule);

            if (restriction is not null)
                throw new InvalidOperationException(restriction);

            if (item.IsLocked || item.IsApproved)
                throw new InvalidOperationException(
                    "This assessment has been locked or finalized. It cannot be changed or reopened.");
        }

        private static AssessmentState ReadState(ComponentItem item) => new(
            item.Label, item.OrderNo, item.Period, item.Kind, item.MaxScore, item.IsMaxScoreConfirmed, item.MaxScoreConfirmedByUserId,
            item.MaxScoreConfirmedAtUtc, item.IsOpenForEncoding, item.IsLocked,
            item.IsApproved, item.WeeklyStatus, item.ActivityTitle,
            item.ActivityRemarks, item.ActivityRecordedByUserId, item.ActivityRecordedAtUtc,
            item.SubmissionDeadlineHistoryJson);

        private static bool HasValidConfirmation(ComponentItem item) =>
            item.IsMaxScoreConfirmed && item.MaxScoreConfirmedAtUtc.HasValue &&
            !string.IsNullOrWhiteSpace(item.MaxScoreConfirmedByUserId) &&
            item.MaxScore > 0m;

        private static void ValidateMaximum(decimal value)
        {
            if (value <= 0m || value > MaximumSupportedScore ||
                decimal.Round(value, 2) != value)
                throw new InvalidOperationException(
                    $"Maximum score must be greater than zero, at most {MaximumSupportedScore:0}, " +
                    "and have no more than two decimal places.");
        }

        private static async Task<bool> HasEvidenceAsync(
            ApplicationDbContext db, int itemId, CancellationToken cancellationToken) =>
            await db.ScoreEntries.AnyAsync(s => s.ComponentItemId == itemId, cancellationToken) ||
            await db.LabActivitySubmissions.AnyAsync(s => s.ComponentItemId == itemId, cancellationToken) ||
            await db.AssessmentScoreRecords.AnyAsync(s => s.ComponentItemId == itemId, cancellationToken);

        private static async Task<TeacherAccess> RequireTeacherAsync(
            ClaimsPrincipal actor, int classOfferingId, ApplicationDbContext db,
            UserManager<ApplicationUser> users, CancellationToken cancellationToken)
        {
            var userId = actor.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (!actor.IsInRole("Teacher") || string.IsNullOrWhiteSpace(userId))
                throw new UnauthorizedAccessException("An approved teacher account is required.");

            var account = await users.FindByIdAsync(userId);
            if (account is null || !await users.IsInRoleAsync(account, "Teacher") ||
                (users.SupportsUserLockout && await users.IsLockedOutAsync(account)))
                throw new UnauthorizedAccessException("Your teacher account is not active.");

            var teacher = await db.TeacherProfiles.AsNoTracking()
                .SingleOrDefaultAsync(t => t.UserId == userId &&
                    t.ApprovalStatus == TeacherApprovalStatus.Approved &&
                    t.Department.IsActive && t.Department.College.IsActive,
                    cancellationToken);

            if (teacher is null)
                throw new UnauthorizedAccessException("An approved teacher profile is required.");

            var offering = await db.ClassOfferings.AsNoTracking()
                .SingleOrDefaultAsync(o => o.ClassOfferingId == classOfferingId &&
                    o.TeacherProfileId == teacher.Id, cancellationToken);

            if (offering is null)
                throw new UnauthorizedAccessException(
                    "The class offering is unavailable to your account.");

            return new TeacherAccess(userId, teacher.DepartmentId, offering);
        }
    }
}
