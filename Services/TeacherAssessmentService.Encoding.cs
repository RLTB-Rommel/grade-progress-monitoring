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
        public sealed record EncodingStudent(int EnrollmentId, string StudentNo,
            string StudentName, AssessmentScoreRecord? Saved, int CorrectionNumber);

        public sealed record EncodingPageData(ClassOffering Offering, int RevisionId,
            int RevisionNumber, DateTime? RevisionUpdatedAtUtc, int ItemId,
            AssessmentState State, ComponentGradingRule Rule, DateTimeOffset? DeadlineUtc,
            string? WriteRestriction, IReadOnlyList<EncodingStudent> Students)
        {
            public bool CanEncode => WriteRestriction is null;
        }

        public sealed record FirstScoreInput(int EnrollmentId, string StudentNo,
            decimal? DirectScore, IReadOnlyList<decimal?>? RubricScores,
            DateTimeOffset? SubmittedAt);

        private sealed record EncodingContext(TeacherAccess Access,
            ActiveConfiguration Active, ComponentItem Item, ComponentGradingRule Rule,
            DateTimeOffset? DeadlineUtc, string? WriteRestriction);

        public async Task<EncodingPageData> LoadEncodingAsync(ClaimsPrincipal actor,
            int classId, int itemId, CancellationToken cancellationToken = default)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var ctx = await RequireEncodingContextAsync(actor, classId, itemId, db, users, cancellationToken);

            var roster = await db.Enrollments.AsNoTracking()
                .Where(e => e.ClassOfferingId == classId)
                .OrderBy(e => e.StudentName).ThenBy(e => e.StudentNo)
                .ToListAsync(cancellationToken);
            var existing = await db.AssessmentScoreRecords.AsNoTracking()
                .Where(s => s.ClassOfferingId == classId && s.ComponentItemId == itemId)
                .ToListAsync(cancellationToken);
            var latest = await AssessmentScoreRecordRules.LoadCurrentScoresAsync(db, existing, cancellationToken);
            foreach (var saved in latest)
                AssessmentScoreRecordRules.Verify(saved.Score, ctx.Item, ctx.Rule,
                    ctx.Active.Revision.Id, ctx.DeadlineUtc);
            var byEnrollment = latest.ToDictionary(s => s.Score.EnrollmentId);

            return new EncodingPageData(ctx.Access.Offering, ctx.Active.Revision.Id,
                ctx.Active.Revision.RevisionNumber, ctx.Active.Revision.UpdatedAtUtc,
                itemId, ReadState(ctx.Item), ctx.Rule, ctx.DeadlineUtc,
                ctx.WriteRestriction, roster.Select(e => new EncodingStudent(
                    e.EnrollmentId, e.StudentNo, e.StudentName,
                    byEnrollment.GetValueOrDefault(e.EnrollmentId)?.Score,
                    byEnrollment.GetValueOrDefault(e.EnrollmentId)?.CorrectionNumber ?? 0)).ToList());
        }

        public async Task<int> SaveFirstScoresAsync(ClaimsPrincipal actor,
            int classId, int itemId, int revisionId, DateTime? revisionUpdatedAtUtc,
            AssessmentState expected, IReadOnlyList<FirstScoreInput> inputs,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(inputs);
            if (inputs.Count == 0) throw new InvalidOperationException("Enter at least one new score.");
            if (inputs.GroupBy(i => i.EnrollmentId).Any(g => g.Count() != 1))
                throw new InvalidOperationException("A student appears more than once in the submitted scores.");

            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            // Never trust the page-load permissions, roster, active revision or setup.
            var ctx = await RequireEncodingContextAsync(actor, classId, itemId, db, users, cancellationToken);
            if (ctx.WriteRestriction is not null)
                throw new InvalidOperationException(ctx.WriteRestriction);
            if (ctx.Active.Revision.Id != revisionId ||
                ctx.Active.Revision.UpdatedAtUtc != revisionUpdatedAtUtc ||
                ReadState(ctx.Item) != expected)
                throw new InvalidOperationException("The grading revision or assessment changed. Refresh before encoding.");

            var enrollmentIds = inputs.Select(i => i.EnrollmentId).ToList();
            var roster = await db.Enrollments.AsNoTracking()
                .Where(e => e.ClassOfferingId == classId && enrollmentIds.Contains(e.EnrollmentId))
                .ToDictionaryAsync(e => e.EnrollmentId, cancellationToken);

            if (roster.Count != enrollmentIds.Count ||
                inputs.Any(i => !roster.TryGetValue(i.EnrollmentId, out var e) || e.StudentNo != i.StudentNo))
                throw new InvalidOperationException("The roster changed. Refresh before encoding.");

            if (await db.AssessmentScoreRecords.AnyAsync(r =>
                r.ComponentItemId == itemId && enrollmentIds.Contains(r.EnrollmentId), cancellationToken))
                throw new InvalidOperationException("At least one score was already saved. Refresh and use Edit Score to correct it.");

            var now = DateTimeOffset.UtcNow;
            var records = new List<AssessmentScoreRecord>();
            foreach (var input in inputs)
            {
                records.Add(BuildScore(ctx, input, now));
            }

            foreach (var record in records)
            {
                db.AuthorizeFirstAssessmentScore(record);
                db.AssessmentScoreRecords.Add(record);
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return records.Count;
            }
            catch (DbUpdateException)
            {
                throw new InvalidOperationException("The scores could not be saved. Refresh to check whether another session already saved them.");
            }
        }

        // Teachers may correct their own recorded raw/rubric scores. The original
        // row is never overwritten; each correction adds a complete audit snapshot.
        public async Task<bool> SaveScoreCorrectionAsync(ClaimsPrincipal actor,
            int classId, int itemId, int revisionId, DateTime? revisionUpdatedAtUtc,
            AssessmentState expected, int originalScoreId, int expectedCorrectionNumber,
            FirstScoreInput input, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(input);
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var ctx = await RequireEncodingContextAsync(actor, classId, itemId, db, users, cancellationToken);
            if (ctx.WriteRestriction is not null)
                throw new InvalidOperationException(ctx.WriteRestriction);
            if (ctx.Active.Revision.Id != revisionId ||
                ctx.Active.Revision.UpdatedAtUtc != revisionUpdatedAtUtc ||
                ReadState(ctx.Item) != expected)
                throw new InvalidOperationException("The grading revision or assessment changed. Refresh before correcting the score.");

            var enrollment = await db.Enrollments.AsNoTracking().SingleOrDefaultAsync(e =>
                e.ClassOfferingId == classId && e.EnrollmentId == input.EnrollmentId, cancellationToken);
            if (enrollment is null || enrollment.StudentNo != input.StudentNo)
                throw new InvalidOperationException("The roster changed. Refresh before correcting scores.");

            var original = await db.AssessmentScoreRecords.AsNoTracking().SingleOrDefaultAsync(s =>
                s.Id == originalScoreId && s.ClassOfferingId == classId &&
                s.ComponentItemId == itemId && s.EnrollmentId == input.EnrollmentId, cancellationToken)
                ?? throw new InvalidOperationException("The original assessment score was not found for this student.");

            AssessmentScoreRecordRules.Verify(original, ctx.Item, ctx.Rule, revisionId, ctx.DeadlineUtc);
            var current = (await AssessmentScoreRecordRules.LoadCurrentScoresAsync(
                db, new[] { original }, cancellationToken)).Single();
            AssessmentScoreRecordRules.Verify(current.Score, ctx.Item, ctx.Rule, revisionId, ctx.DeadlineUtc);
            if (current.CorrectionNumber != expectedCorrectionNumber)
                throw new InvalidOperationException("Another correction has already been saved. Refresh to see the current score.");

            var now = DateTimeOffset.UtcNow;
            if (now.UtcDateTime < current.Score.EncodedAtUtc)
                throw new InvalidOperationException("The system clock is earlier than the last score update. Please refresh later.");

            var proposed = BuildScore(ctx, input, now);
            // No audit entry for a save that has not changed any input.
            if (current.Score.DirectScore == proposed.DirectScore &&
                current.Score.RubricScoresJson == proposed.RubricScoresJson &&
                current.Score.SubmittedAtUtc == proposed.SubmittedAtUtc)
                return false;

            var correction = new AssessmentScoreCorrection
            {
                AssessmentScoreRecordId = original.Id,
                CorrectionNumber = checked(current.CorrectionNumber + 1),
                DirectScore = proposed.DirectScore,
                RubricScoresJson = proposed.RubricScoresJson,
                SubmittedAtUtc = proposed.SubmittedAtUtc,
                EarnedPoints = proposed.EarnedPoints,
                DaysLate = proposed.DaysLate,
                DeductionPoints = proposed.DeductionPoints,
                Forfeited = proposed.Forfeited,
                FinalRawScore = proposed.FinalRawScore,
                CorrectedByUserId = ctx.Access.UserId,
                CorrectedAtUtc = now.UtcDateTime
            };
            db.AuthorizeAssessmentScoreCorrection(correction);
            db.AssessmentScoreCorrections.Add(correction);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return true;
            }
            catch (DbUpdateException)
            {
                throw new InvalidOperationException("The correction could not be saved. Refresh to check whether another session already corrected it.");
            }
        }

        private static AssessmentScoreRecord BuildScore(EncodingContext ctx,
            FirstScoreInput input, DateTimeOffset now)
        {
            var rule = ctx.Rule;
            if (rule.EntryMode == AssessmentEntryMode.Rubric &&
                (input.RubricScores is null || input.RubricScores.Count != rule.RubricCriteria.Count))
                throw new InvalidOperationException("Enter the approved rubric criteria for " + input.StudentNo + ".");
            if (!rule.LateSubmission.IsEnabled && input.SubmittedAt.HasValue)
                throw new InvalidOperationException("Submission time is not required by this assessment.");
            if (rule.LateSubmission.IsEnabled &&
                (!input.SubmittedAt.HasValue || input.SubmittedAt.Value > now))
                throw new InvalidOperationException("Enter the actual submission date and time, not a future or fabricated date, for " + input.StudentNo + ".");

            var calculated = AssessmentScoringRules.Calculate(rule, ctx.Item.MaxScore,
                input.DirectScore, input.RubricScores, ctx.DeadlineUtc, input.SubmittedAt);

            if (calculated is null)
                throw new InvalidOperationException("Complete the required raw score or rubric for " + input.StudentNo + ". Incomplete scores cannot be saved or used to clear a recorded grade.");

            var record = new AssessmentScoreRecord
            {
                ClassOfferingId = ctx.Access.Offering.ClassOfferingId,
                EnrollmentId = input.EnrollmentId,
                ComponentItemId = ctx.Item.ComponentItemId,
                GradingConfigurationRevisionId = ctx.Active.Revision.Id,
                MaximumScore = ctx.Item.MaxScore,
                DirectScore = input.DirectScore,
                RubricScoresJson = input.RubricScores is null ? null :
                    JsonSerializer.Serialize(input.RubricScores.ToArray()),
                EffectiveDeadlineUtc = ctx.DeadlineUtc?.UtcDateTime,
                SubmittedAtUtc = input.SubmittedAt?.UtcDateTime,
                EarnedPoints = calculated.EarnedPoints,
                DaysLate = calculated.DaysLate,
                DeductionPoints = calculated.DeductionPoints,
                Forfeited = calculated.Forfeited,
                FinalRawScore = calculated.FinalRawScore,
                EncodedByUserId = ctx.Access.UserId,
                EncodedAtUtc = now.UtcDateTime
            };

            AssessmentScoreRecordRules.Verify(record, ctx.Item, rule, ctx.Active.Revision.Id, ctx.DeadlineUtc);
            return record;
        }

        private static async Task<EncodingContext> RequireEncodingContextAsync(
            ClaimsPrincipal actor, int classId, int itemId, ApplicationDbContext db,
            UserManager<ApplicationUser> users, CancellationToken token)
        {
            var access = await RequireTeacherAsync(actor, classId, db, users, token);
            var active = await LoadActiveAsync(db, access, token)
                ?? throw new InvalidOperationException("Activate an approved grading revision first.");
            var items = active.Components.Where(c => c.IsEnabled)
                .Select(c => c.GradingComponentId).ToList();
            var item = await db.ComponentItems.AsNoTracking()
                .SingleOrDefaultAsync(i => i.ComponentItemId == itemId && items.Contains(i.GradingComponentId), token)
                ?? throw new UnauthorizedAccessException("This assessment is not available to your account.");

            var type = active.Components.Single(c => c.GradingComponentId == item.GradingComponentId).ComponentType;
            var rule = active.Definition.Components.Single(c => c.ComponentType == type && c.IsEnabled);
            var restriction = RestrictionFor(item, rule);
            if (restriction is not null) throw new InvalidOperationException(restriction);
            if (!HasValidConfirmation(item))
                throw new InvalidOperationException("Confirm the actual assessment maximum first.");
            ValidateMaximum(item.MaxScore);
            if (rule.EntryMode == AssessmentEntryMode.Rubric && item.MaxScore != AssessmentScoringRules.RequiredMaximum(rule))
                throw new InvalidOperationException("The confirmed maximum does not match the approved rubric.");

            DateTimeOffset? deadline = null;
            if (rule.LateSubmission.IsEnabled)
                deadline = AssessmentScoringRules.ReadDeadlineHistory(item.SubmissionDeadlineHistoryJson)
                    .LastOrDefault()?.DeadlineUtc
                    ?? throw new InvalidOperationException("Record the approved submission deadline first.");

            string? writeRestriction = !item.IsOpenForEncoding || item.IsLocked || item.IsApproved
                ? "Encoding is closed, locked or finalized. Saved scores are read-only."
                : null;
            if (await db.ScoreEntries.AnyAsync(s => s.ComponentItemId == itemId, token) ||
                await db.LabActivitySubmissions.AnyAsync(s => s.ComponentItemId == itemId, token))
                writeRestriction = "This assessment contains legacy score evidence and requires audited review before Version 2 encoding.";

            return new EncodingContext(access, active, item, rule, deadline, writeRestriction);
        }
    }

    // Shared verification and projection. Never feed a net score back through
    // the late deduction calculation, or transmute it twice.
    public static class AssessmentScoreRecordRules
    {
        public sealed record CurrentScore(AssessmentScoreRecord Score, int CorrectionNumber);

        public static async Task<IReadOnlyList<CurrentScore>> LoadCurrentScoresAsync(
            ApplicationDbContext db, IReadOnlyList<AssessmentScoreRecord> originals,
            CancellationToken cancellationToken = default)
        {
            if (originals.Count == 0) return Array.Empty<CurrentScore>();
            var originalIds = originals.Select(s => s.Id).ToList();
            // The caller first scopes the original records to the authorized class
            // and enrollment(s). Only corrections to those records are queried.
            var corrections = await db.AssessmentScoreCorrections.AsNoTracking()
                .Where(c => originalIds.Contains(c.AssessmentScoreRecordId))
                .ToListAsync(cancellationToken);
            var histories = corrections.ToLookup(c => c.AssessmentScoreRecordId);
            var latest = new List<CurrentScore>(originals.Count);
            foreach (var original in originals)
            {
                var current = original;
                int number = 0;
                foreach (var correction in histories[original.Id].OrderBy(c => c.CorrectionNumber))
                {
                    if (correction.CorrectionNumber != number + 1 ||
                        correction.CorrectedAtUtc == default ||
                        correction.CorrectedAtUtc < current.EncodedAtUtc ||
                        string.IsNullOrWhiteSpace(correction.CorrectedByUserId))
                        throw new InvalidOperationException("The score correction history requires review.");
                    number = correction.CorrectionNumber;
                    // Detached, in-memory projection only. Never save this as
                    // AssessmentScoreRecord or add the correction twice.
                    current = new AssessmentScoreRecord
                    {
                        Id = original.Id,
                        ClassOfferingId = original.ClassOfferingId,
                        EnrollmentId = original.EnrollmentId,
                        ComponentItemId = original.ComponentItemId,
                        GradingConfigurationRevisionId = original.GradingConfigurationRevisionId,
                        MaximumScore = original.MaximumScore,
                        EffectiveDeadlineUtc = original.EffectiveDeadlineUtc,
                        DirectScore = correction.DirectScore,
                        RubricScoresJson = correction.RubricScoresJson,
                        SubmittedAtUtc = correction.SubmittedAtUtc,
                        EarnedPoints = correction.EarnedPoints,
                        DaysLate = correction.DaysLate,
                        DeductionPoints = correction.DeductionPoints,
                        Forfeited = correction.Forfeited,
                        FinalRawScore = correction.FinalRawScore,
                        EncodedByUserId = correction.CorrectedByUserId,
                        EncodedAtUtc = correction.CorrectedAtUtc
                    };
                }
                latest.Add(new CurrentScore(current, number));
            }
            return latest;
        }

        public static DateTimeOffset? AsUtcOffset(DateTime? value)
            => value.HasValue
                ? new DateTimeOffset(DateTime.SpecifyKind(value.Value, DateTimeKind.Utc))
                : null;

        public static IReadOnlyList<decimal?>? ReadRubric(AssessmentScoreRecord record)
            => record.RubricScoresJson is null ? null :
                JsonSerializer.Deserialize<decimal?[]>(record.RubricScoresJson)
                    ?? throw new InvalidOperationException("Invalid rubric evidence.");

        public static GradeComputationService.AssessmentScore ToInput(
            AssessmentScoreRecord record, ComponentItem item, ComponentGradingRule rule)
            => new(item.ComponentItemId, rule.ComponentType, item.Label, record.MaximumScore,
                record.DirectScore, item.Period, item.Kind, item.WeeklyStatus, item.ActivityTitle,
                ReadRubric(record), AsUtcOffset(record.EffectiveDeadlineUtc),
                AsUtcOffset(record.SubmittedAtUtc));

        public static void Verify(AssessmentScoreRecord record, ComponentItem item,
            ComponentGradingRule rule, int revisionId, DateTimeOffset? expectedDeadline)
        {
            if (record.ComponentItemId != item.ComponentItemId ||
                record.GradingConfigurationRevisionId != revisionId ||
                record.MaximumScore != item.MaxScore || !item.IsMaxScoreConfirmed ||
                AsUtcOffset(record.EffectiveDeadlineUtc) != expectedDeadline ||
                record.EncodedAtUtc == default ||
                string.IsNullOrWhiteSpace(record.EncodedByUserId) ||
                (record.SubmittedAtUtc.HasValue && record.SubmittedAtUtc.Value > record.EncodedAtUtc))
                throw new InvalidOperationException("Assessment evidence conflicts with the active grading configuration.");

            var calculated = AssessmentScoringRules.Calculate(rule, record.MaximumScore,
                record.DirectScore, ReadRubric(record),
                AsUtcOffset(record.EffectiveDeadlineUtc), AsUtcOffset(record.SubmittedAtUtc));

            if (calculated is null || calculated.EarnedPoints != record.EarnedPoints ||
                calculated.DaysLate != record.DaysLate ||
                calculated.DeductionPoints != record.DeductionPoints ||
                calculated.Forfeited != record.Forfeited || calculated.FinalRawScore != record.FinalRawScore)
                throw new InvalidOperationException("Saved assessment evidence requires reviewed correction.");
        }
    }
}
