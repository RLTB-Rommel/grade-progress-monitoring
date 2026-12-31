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
    public sealed class GradingConfigurationWorkflowService
    {
        private readonly IServiceScopeFactory _scopeFactory;

        public GradingConfigurationWorkflowService(IServiceScopeFactory scopeFactory)
        {
            _scopeFactory = scopeFactory;
        }

        public sealed record ReviewDestination(
            string RequiredRole,
            string? ReviewerName,
            bool IsAvailable);

        public sealed record TeacherConfigurationData(
            ClassOffering Offering,
            GradingConfigurationDefinition Configuration,
            IReadOnlyList<GradingConfigurationRevision> Revisions,
            ReviewDestination ReviewDestination,
            bool RequiresJustification)
        {
            public GradingConfigurationRevision? LatestRevision =>
                Revisions.FirstOrDefault();

            public GradingConfigurationRevision? ActiveRevision =>
                Revisions.SingleOrDefault(r =>
                    r.Status == GradingConfigurationStatus.Locked);
        }

        public sealed record SubmissionResult(
            int RevisionId,
            ReviewDestination ReviewDestination);

        private sealed record TeacherAccess(
            string UserId,
            int DepartmentId,
            int CollegeId,
            ClassOffering Offering);

        // ==================================================
        // LOAD TEACHER CONFIGURATION AND REVISION HISTORY
        // ==================================================

        public async Task<TeacherConfigurationData> GetTeacherConfigurationAsync(
            ClaimsPrincipal actor,
            int classOfferingId,
            CancellationToken cancellationToken = default)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();

            var db = scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

            var users = scope.ServiceProvider
                .GetRequiredService<UserManager<ApplicationUser>>();

            var access = await RequireTeacherAsync(
                actor, classOfferingId, db, users, cancellationToken);

            var revisions = await db.GradingConfigurationRevisions
                .AsNoTracking()
                .Where(r => r.ClassOfferingId == classOfferingId)
                .OrderByDescending(r => r.RevisionNumber)
                .ToListAsync(cancellationToken);

            var latest = revisions.FirstOrDefault();

            var configuration = latest is null
                ? GradingConfigurationRules.CreateDefault(access.Offering.ClassType)
                : ReadConfiguration(latest.ConfigurationJson);

            var requiresJustification = await RequiresJustificationAsync(
                db, classOfferingId, latest, cancellationToken);

            var destination = await ResolveReviewerAsync(
                access, db, users, cancellationToken);

            return new TeacherConfigurationData(
                access.Offering,
                configuration,
                revisions,
                destination,
                requiresJustification);
        }

        // ==================================================
        // CREATE OR UPDATE A VALID DRAFT
        // ==================================================

        // The expected revision ID and timestamp come from the last
        // database read, not from the editable configuration itself.
        public async Task<int> SaveDraftAsync(
            ClaimsPrincipal actor,
            int classOfferingId,
            GradingConfigurationDefinition configuration,
            string? changeJustification,
            int? expectedLatestRevisionId,
            DateTime? expectedUpdatedAtUtc,
            CancellationToken cancellationToken = default)
        {
            GradingConfigurationRules.ValidateOrThrow(configuration);

            var snapshot = JsonSerializer.Serialize(configuration);
            var proposal = ReadConfiguration(snapshot);
            var justification = NormalizeJustification(changeJustification);

            return await RunTeacherWriteAsync<GradingConfigurationRevision, int>(
                actor, classOfferingId,
                async (db, users, access) =>
                {
                    var latest = await GetLatestAsync(
                        db, classOfferingId, cancellationToken);

                    EnsureExpectedRevision(
                        latest, expectedLatestRevisionId, expectedUpdatedAtUtc);

                    await EnsureNoOtherOpenRevisionAsync(
                        db, classOfferingId, latest?.Id, cancellationToken);

                    if (latest?.Status == GradingConfigurationStatus.PendingApproval)
                        throw new InvalidOperationException(
                            "This configuration is awaiting approval.");

                    if (latest?.Status == GradingConfigurationStatus.Approved)
                        throw new InvalidOperationException(
                            "The approved configuration is awaiting presentation and activation.");

                    var protection = await GradingConfigurationProtection.AssessAsync(
                        db, classOfferingId, proposal, cancellationToken);
                    protection.ThrowIfProhibited();

                    var requiresJustification = await RequiresJustificationAsync(
                        db, classOfferingId, latest, cancellationToken);

                    if (requiresJustification && justification is null)
                        throw new InvalidOperationException(
                            "A justification is required for a grading configuration revision.");

                    if (latest?.Status == GradingConfigurationStatus.Draft)
                    {
                        EnsureDraftOwnership(latest, access);

                        latest.ConfigurationJson = snapshot;
                        latest.ChangeJustification = justification;

                        // Assessment maximum scores must be confirmed
                        // before items can be opened for encoding.
                        latest.OpenAllItemsForEncoding = false;
                        latest.UpdatedAtUtc = NextTimestamp(latest);

                        return latest;
                    }

                    if (latest is not null &&
                        latest.Status != GradingConfigurationStatus.Returned &&
                        latest.Status != GradingConfigurationStatus.Rejected &&
                        latest.Status != GradingConfigurationStatus.Locked &&
                        latest.Status != GradingConfigurationStatus.Superseded)
                    {
                        throw new InvalidOperationException(
                            "The previous configuration has an invalid workflow status.");
                    }

                    var now = DateTime.UtcNow;

                    var draft = new GradingConfigurationRevision
                    {
                        ClassOfferingId = classOfferingId,
                        DepartmentId = access.DepartmentId,

                        RevisionNumber = checked((latest?.RevisionNumber ?? 0) + 1),
                        PreviousRevisionId = latest?.Id,

                        ConfigurationJson = snapshot,
                        OpenAllItemsForEncoding = false,
                        Status = GradingConfigurationStatus.Draft,
                        ChangeJustification = justification,

                        CreatedByUserId = access.UserId,
                        CreatedAtUtc = now,
                        UpdatedAtUtc = now
                    };

                    db.GradingConfigurationRevisions.Add(draft);

                    return draft;
                },
                result => result.Id,
                cancellationToken);
        }

        // ==================================================
        // SUBMIT A SAVED DRAFT FOR INDEPENDENT APPROVAL
        // ==================================================

        public async Task<SubmissionResult> SubmitDraftAsync(
            ClaimsPrincipal actor,
            int classOfferingId,
            int revisionId,
            DateTime? expectedUpdatedAtUtc,
            CancellationToken cancellationToken = default)
        {
            return await RunTeacherWriteAsync<SubmissionResult, SubmissionResult>(
                actor, classOfferingId,
                async (db, users, access) =>
                {
                    var latest = await GetLatestAsync(
                        db, classOfferingId, cancellationToken);

                    EnsureExpectedRevision(
                        latest, revisionId, expectedUpdatedAtUtc);

                    if (latest is null ||
                        latest.Status != GradingConfigurationStatus.Draft)
                        throw new InvalidOperationException(
                            "Only a saved draft can be submitted.");

                    EnsureDraftOwnership(latest, access);

                    await EnsureNoOtherOpenRevisionAsync(
                        db, classOfferingId, latest.Id, cancellationToken);

                    // Revalidate the actual saved snapshot and current evidence.
                    var proposal = ReadConfiguration(latest.ConfigurationJson);
                    var protection = await GradingConfigurationProtection.AssessAsync(
                        db, classOfferingId, proposal, cancellationToken);
                    protection.ThrowIfProhibited();

                    if (await RequiresJustificationAsync(
                            db, classOfferingId, latest, cancellationToken) &&
                        string.IsNullOrWhiteSpace(latest.ChangeJustification))
                    {
                        throw new InvalidOperationException(
                            "A revision justification is required.");
                    }

                    var destination = await ResolveReviewerAsync(
                        access, db, users, cancellationToken);

                    var now = NextTimestamp(latest);

                    latest.Status = GradingConfigurationStatus.PendingApproval;
                    latest.SubmittedByUserId = access.UserId;
                    latest.SubmittedAtUtc = now;
                    latest.UpdatedAtUtc = now;

                    // When no eligible independent reviewer is designated,
                    // retain PendingApproval. Never auto-approve.
                    return new SubmissionResult(latest.Id, destination);
                },
                result => result,
                cancellationToken);
        }

        // ==================================================
        // RECORD PRESENTATION OF AN APPROVED CONFIGURATION
        // ==================================================

        public async Task<int> RecordPresentationAsync(
            ClaimsPrincipal actor,
            int classOfferingId,
            int revisionId,
            DateTime? expectedUpdatedAtUtc,
            DateTimeOffset presentedAt,
            string? presentationRemarks,
            bool presentationConfirmed,
            CancellationToken cancellationToken = default)
        {
            if (!presentationConfirmed)
                throw new InvalidOperationException(
                    "Confirm that the approved grading configuration was presented to students.");

            presentationRemarks = presentationRemarks?.Trim();

            if (string.IsNullOrWhiteSpace(presentationRemarks))
                presentationRemarks = null;
            else if (presentationRemarks.Length > 2000)
                throw new InvalidOperationException(
                    "Presentation remarks cannot exceed 2000 characters.");

            var presentedAtUtc = presentedAt.UtcDateTime;

            return await RunTeacherWriteAsync<GradingConfigurationRevision, int>(
                actor, classOfferingId,
                async (db, users, access) =>
                {
                    var revision = await RequireApprovedRevisionAsync(
                        db, access, revisionId, expectedUpdatedAtUtc,
                        cancellationToken);

                    if (revision.PresentedByUserId is not null ||
                        revision.PresentedAtUtc.HasValue ||
                        revision.PresentationRecordedAtUtc.HasValue ||
                        revision.PresentationRemarks is not null)
                        throw new InvalidOperationException(
                            "Presentation has already been recorded. " +
                            "The existing record cannot be overwritten.");

                    if (presentedAtUtc < revision.ReviewedAtUtc!.Value ||
                        presentedAtUtc > DateTime.UtcNow)
                        throw new InvalidOperationException(
                            "Presentation must have taken place after approval " +
                            "and cannot be recorded for a future date or time.");

                    var now = NextTimestamp(revision);

                    revision.PresentedByUserId = access.UserId;
                    revision.PresentedAtUtc = presentedAtUtc;
                    revision.PresentationRecordedAtUtc = now;
                    revision.PresentationRemarks = presentationRemarks;
                    revision.UpdatedAtUtc = now;

                    // Presentation alone does not activate the configuration.
                    return revision;
                },
                result => result.Id,
                cancellationToken);
        }

        // ==================================================
        // ACTIVATE AND LOCK AN APPROVED, PRESENTED REVISION
        // ==================================================

        public async Task<int> ActivateApprovedAsync(
            ClaimsPrincipal actor,
            int classOfferingId,
            int revisionId,
            DateTime? expectedUpdatedAtUtc,
            bool activationConfirmed,
            CancellationToken cancellationToken = default)
        {
            if (!activationConfirmed)
                throw new InvalidOperationException(
                    "Confirm activation and locking of the approved configuration.");

            await using var scope = _scopeFactory.CreateAsyncScope();

            var db = scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

            var users = scope.ServiceProvider
                .GetRequiredService<UserManager<ApplicationUser>>();

            var templateService = scope.ServiceProvider
                .GetRequiredService<GradingTemplateService>();

            // All superseding, component generation and locking must
            // succeed together, or none of them become permanent.
            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var access = await RequireTeacherAsync(
                actor, classOfferingId, db, users, cancellationToken);

            var revision = await RequireApprovedRevisionAsync(
                db, access, revisionId, expectedUpdatedAtUtc,
                cancellationToken);

            if (revision.PresentedByUserId != access.UserId ||
                !revision.PresentedAtUtc.HasValue ||
                !revision.PresentationRecordedAtUtc.HasValue ||
                revision.PresentedAtUtc.Value < revision.ReviewedAtUtc!.Value ||
                revision.PresentedAtUtc.Value > revision.PresentationRecordedAtUtc.Value ||
                revision.PresentedAtUtc.Value > DateTime.UtcNow)
                throw new InvalidOperationException(
                    "A valid presentation to students must be recorded before activation.");

            // Use exactly the approved immutable snapshot.
            var configuration = ReadConfiguration(revision.ConfigurationJson);

            // Recheck just before activation: student records may have been
            // encoded after approval. Independent approval cannot bypass this rule.
            var protection = await GradingConfigurationProtection.AssessAsync(
                db, classOfferingId, configuration, cancellationToken);
            protection.ThrowIfProhibited();

            // Keep the temporary activation hold until impact analysis and audit
            // are implemented, including attendance when it affects grades.
            if (protection.HasGradingEvidence)
                throw new InvalidOperationException(
                    "This class already has student assessment records affecting grades. " +
                    "Activation must wait for the grade-impact audit workflow.");

            var previousActive = await db.GradingConfigurationRevisions
                .SingleOrDefaultAsync(r =>
                    r.ClassOfferingId == classOfferingId &&
                    r.Status == GradingConfigurationStatus.Locked,
                    cancellationToken);

            if (previousActive is not null &&
                previousActive.RevisionNumber >= revision.RevisionNumber)
                throw new InvalidOperationException(
                    "The current active revision is inconsistent with the approved revision.");

            var now = NextTimestamp(revision);

            if (previousActive is not null)
            {
                var previousUpdated = NextTimestamp(previousActive);

                if (previousUpdated > now)
                    now = previousUpdated;
            }

            try
            {
                // The unique filtered index permits only one Locked revision.
                // Supersede the old revision first, within the SAME transaction.
                // This SaveChanges is not a commit.
                if (previousActive is not null)
                {
                    previousActive.Status = GradingConfigurationStatus.Superseded;
                    previousActive.SupersededAtUtc = now;
                    previousActive.UpdatedAtUtc = now;

                    await db.SaveChangesAsync(cancellationToken);
                }

                // This service uses the same scoped DbContext and transaction.
                // It retains existing assessments and never deletes scores.
                await templateService.PrepareTemplateAsync(
                    classOfferingId, configuration);

                // Keep all assessment items closed until the maximum-score
                // confirmation and controlled encoding workflow is completed.
                db.ChangeTracker.DetectChanges();

                foreach (var component in db.GradingComponents.Local.Where(c =>
                    c.ClassOfferingId == classOfferingId))
                {
                    foreach (var item in component.Items)
                        item.IsOpenForEncoding = false;
                }

                revision.Status = GradingConfigurationStatus.Locked;
                revision.ActivatedAtUtc = now;
                revision.LockedAtUtc = now;
                revision.UpdatedAtUtc = now;

                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return revision.Id;
            }
            catch (DbUpdateConcurrencyException ex)
            {
                throw new InvalidOperationException(
                    "Another operation has changed the configuration. " +
                    "Refresh the page before attempting activation again.",
                    ex);
            }
        }

        // ==================================================
        // VERIFY THE APPROVED REVISION AND HISTORICAL REVIEW
        // ==================================================

        private static async Task<GradingConfigurationRevision>
            RequireApprovedRevisionAsync(
                ApplicationDbContext db,
                TeacherAccess access,
                int revisionId,
                DateTime? expectedUpdatedAtUtc,
                CancellationToken cancellationToken)
        {
            var classOfferingId = access.Offering.ClassOfferingId;

            var latest = await GetLatestAsync(
                db, classOfferingId, cancellationToken);

            EnsureExpectedRevision(latest, revisionId, expectedUpdatedAtUtc);

            if (latest is null ||
                latest.Status != GradingConfigurationStatus.Approved)
                throw new InvalidOperationException(
                    "Only the latest independently approved configuration can be presented or activated.");

            EnsureDraftOwnership(latest, access);

            await EnsureNoOtherOpenRevisionAsync(
                db, classOfferingId, latest.Id, cancellationToken);

            if (latest.SubmittedByUserId != access.UserId ||
                !latest.SubmittedAtUtc.HasValue ||
                string.IsNullOrWhiteSpace(latest.ReviewedByUserId) ||
                latest.ReviewedByUserId == access.UserId ||
                !latest.ReviewedAtUtc.HasValue ||
                latest.ReviewedAtUtc.Value < latest.SubmittedAtUtc.Value ||
                !latest.ResponsibilityAcknowledged ||
                string.IsNullOrWhiteSpace(latest.ResponsibilityStatement))
                throw new InvalidOperationException(
                    "The independent approval and responsibility acknowledgement are incomplete.");

            if (latest.ActivatedAtUtc.HasValue ||
                latest.LockedAtUtc.HasValue ||
                latest.SupersededAtUtc.HasValue)
                throw new InvalidOperationException(
                    "The approved revision has inconsistent activation records.");

            await VerifyHistoricalReviewAuthorityAsync(
                db, access, latest, cancellationToken);

            ReadConfiguration(latest.ConfigurationJson);

            return latest;
        }

        private static async Task VerifyHistoricalReviewAuthorityAsync(
            ApplicationDbContext db,
            TeacherAccess access,
            GradingConfigurationRevision revision,
            CancellationToken cancellationToken)
        {
            // Verify the designation at the original review date, not
            // merely the identity role currently held by the reviewer.
            var reviewTime = revision.ReviewedAtUtc!.Value;
            var reviewerId = revision.ReviewedByUserId!;

            var submitterWasHead = await db.DepartmentHeadAssignments
                .AnyAsync(a =>
                    a.DepartmentId == revision.DepartmentId &&
                    a.UserId == revision.SubmittedByUserId &&
                    a.AssignedAtUtc <= reviewTime &&
                    (!a.EndedAtUtc.HasValue || a.EndedAtUtc > reviewTime),
                    cancellationToken);

            bool authorityVerified;

            if (submitterWasHead)
            {
                authorityVerified = await db.CollegeSecretaryAssignments
                    .AnyAsync(a =>
                        a.CollegeId == access.CollegeId &&
                        a.UserId == reviewerId &&
                        a.AssignedAtUtc <= reviewTime &&
                        (!a.EndedAtUtc.HasValue || a.EndedAtUtc > reviewTime),
                        cancellationToken);
            }
            else
            {
                authorityVerified = await db.DepartmentHeadAssignments
                    .AnyAsync(a =>
                        a.DepartmentId == revision.DepartmentId &&
                        a.UserId == reviewerId &&
                        a.AssignedAtUtc <= reviewTime &&
                        (!a.EndedAtUtc.HasValue || a.EndedAtUtc > reviewTime),
                        cancellationToken);
            }

            if (!authorityVerified)
                throw new InvalidOperationException(
                    "The historical review authority could not be verified. " +
                    "The configuration must undergo administrative review before activation.");
        }

        // ==================================================
        // RESOLVE THE APPROPRIATE INDEPENDENT REVIEWER
        // ==================================================

        private static async Task<ReviewDestination> ResolveReviewerAsync(
            TeacherAccess access,
            ApplicationDbContext db,
            UserManager<ApplicationUser> users,
            CancellationToken cancellationToken)
        {
            var head = await db.DepartmentHeadAssignments
                .AsNoTracking()
                .SingleOrDefaultAsync(a =>
                    a.DepartmentId == access.DepartmentId &&
                    a.EndedAtUtc == null,
                    cancellationToken);

            string role = "DepartmentHead";
            string? reviewerId = head?.UserId;

            // When the requesting teacher is the department head,
            // route the teacher's own request to the college secretary.
            if (head is not null && head.UserId == access.UserId)
            {
                role = "CollegeSecretary";

                var secretary = await db.CollegeSecretaryAssignments
                    .AsNoTracking()
                    .SingleOrDefaultAsync(a =>
                        a.CollegeId == access.CollegeId &&
                        a.EndedAtUtc == null,
                        cancellationToken);

                reviewerId = secretary?.UserId;
            }

            // No automatic Admin fallback and no self-approval.
            if (string.IsNullOrWhiteSpace(reviewerId) ||
                reviewerId == access.UserId)
                return new ReviewDestination(role, null, false);

            var reviewer = await users.FindByIdAsync(reviewerId);

            if (reviewer is null ||
                !await users.IsInRoleAsync(reviewer, role) ||
                !await users.IsInRoleAsync(reviewer, "Teacher") ||
                (users.SupportsUserLockout && await users.IsLockedOutAsync(reviewer)))
            {
                return new ReviewDestination(role, null, false);
            }

            var reviewerProfile = await db.TeacherProfiles
                .AsNoTracking()
                .SingleOrDefaultAsync(t =>
                    t.UserId == reviewerId &&
                    t.ApprovalStatus == TeacherApprovalStatus.Approved &&
                    t.Department.IsActive &&
                    t.Department.College.IsActive &&
                    t.Department.CollegeId == access.CollegeId &&
                    (role == "CollegeSecretary" ||
                     t.DepartmentId == access.DepartmentId),
                    cancellationToken);

            return reviewerProfile is null
                ? new ReviewDestination(role, null, false)
                : new ReviewDestination(role, reviewerProfile.FullName, true);
        }

        // ==================================================
        // AUTHORIZE THE CLASS OWNER
        // ==================================================

        private static async Task<TeacherAccess> RequireTeacherAsync(
            ClaimsPrincipal actor,
            int classOfferingId,
            ApplicationDbContext db,
            UserManager<ApplicationUser> users,
            CancellationToken cancellationToken)
        {
            var userId = actor.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (!actor.IsInRole("Teacher") ||
                string.IsNullOrWhiteSpace(userId))
                throw new UnauthorizedAccessException(
                    "An approved teacher account is required.");

            var account = await users.FindByIdAsync(userId);

            if (account is null ||
                !await users.IsInRoleAsync(account, "Teacher") ||
                (users.SupportsUserLockout && await users.IsLockedOutAsync(account)))
                throw new UnauthorizedAccessException(
                    "Your teacher account is not active.");

            var teacher = await db.TeacherProfiles
                .AsNoTracking()
                .Include(t => t.Department)
                .SingleOrDefaultAsync(t =>
                    t.UserId == userId &&
                    t.ApprovalStatus == TeacherApprovalStatus.Approved &&
                    t.Department.IsActive &&
                    t.Department.College.IsActive,
                    cancellationToken);

            if (teacher is null)
                throw new UnauthorizedAccessException(
                    "An approved teacher profile is required.");

            var offering = await db.ClassOfferings.AsNoTracking()
                .SingleOrDefaultAsync(o =>
                    o.ClassOfferingId == classOfferingId &&
                    o.TeacherProfileId == teacher.Id,
                    cancellationToken);

            if (offering is null)
                throw new UnauthorizedAccessException(
                    "The class offering is unavailable to your account.");

            return new TeacherAccess(
                userId, teacher.DepartmentId,
                teacher.Department.CollegeId, offering);
        }

        // ==================================================
        // VALIDATION AND CONCURRENCY HELPERS
        // ==================================================

        private static Task<GradingConfigurationRevision?> GetLatestAsync(
            ApplicationDbContext db,
            int classOfferingId,
            CancellationToken cancellationToken)
        {
            return db.GradingConfigurationRevisions
                .Where(r => r.ClassOfferingId == classOfferingId)
                .OrderByDescending(r => r.RevisionNumber)
                .FirstOrDefaultAsync(cancellationToken);
        }

        private static void EnsureExpectedRevision(
            GradingConfigurationRevision? latest,
            int? expectedRevisionId,
            DateTime? expectedUpdatedAtUtc)
        {
            if (latest?.Id != expectedRevisionId ||
                latest?.UpdatedAtUtc != expectedUpdatedAtUtc)
                throw new InvalidOperationException(
                    "The grading configuration has changed. Refresh and try again.");
        }

        private static async Task EnsureNoOtherOpenRevisionAsync(
            ApplicationDbContext db,
            int classOfferingId,
            int? latestRevisionId,
            CancellationToken cancellationToken)
        {
            var excludedId = latestRevisionId.GetValueOrDefault();

            var exists = await db.GradingConfigurationRevisions.AnyAsync(r =>
                r.ClassOfferingId == classOfferingId &&
                r.Id != excludedId &&
                (r.Status == GradingConfigurationStatus.Draft ||
                 r.Status == GradingConfigurationStatus.PendingApproval ||
                 r.Status == GradingConfigurationStatus.Approved),
                cancellationToken);

            if (exists)
                throw new InvalidOperationException(
                    "Another grading configuration workflow is already open.");
        }

        private static void EnsureDraftOwnership(
            GradingConfigurationRevision draft, TeacherAccess access)
        {
            if (draft.CreatedByUserId != access.UserId ||
                draft.DepartmentId != access.DepartmentId)
                throw new UnauthorizedAccessException(
                    "This draft requires a formal reassignment or administrative review.");
        }

        private static async Task<bool> RequiresJustificationAsync(
            ApplicationDbContext db,
            int classOfferingId,
            GradingConfigurationRevision? latest,
            CancellationToken cancellationToken)
        {
            // Changes following a prior submitted revision, or replacing
            // existing grading components, require an explanation.
            if (latest is not null &&
                (latest.PreviousRevisionId.HasValue ||
                 latest.Status != GradingConfigurationStatus.Draft))
                return true;

            return await db.GradingComponents.AnyAsync(c =>
                c.ClassOfferingId == classOfferingId,
                cancellationToken);
        }

        private static string? NormalizeJustification(string? value)
        {
            value = value?.Trim();

            if (string.IsNullOrWhiteSpace(value))
                return null;

            if (value.Length > 4000)
                throw new InvalidOperationException(
                    "The change justification cannot exceed 4000 characters.");

            return value;
        }

        private static DateTime NextTimestamp(GradingConfigurationRevision revision)
        {
            var previous = revision.UpdatedAtUtc ?? revision.CreatedAtUtc;
            var now = DateTime.UtcNow;

            // Keep concurrency timestamps distinct even on fast saves.
            return now > previous.AddMilliseconds(1)
                ? now
                : previous.AddMilliseconds(1);
        }

        private static GradingConfigurationDefinition ReadConfiguration(string json)
        {
            GradingConfigurationDefinition? definition;

            try
            {
                definition =
                    JsonSerializer.Deserialize<GradingConfigurationDefinition>(json);
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException(
                    "The stored grading configuration is invalid and requires review.", ex);
            }

            GradingConfigurationRules.ValidateOrThrow(definition);

            return definition!;
        }

        // ==================================================
        // AUTHORIZED TRANSACTION FOR ALL TEACHER WRITES
        // ==================================================

        private async Task<TResult> RunTeacherWriteAsync<TIntermediate, TResult>(
            ClaimsPrincipal actor,
            int classOfferingId,
            Func<ApplicationDbContext, UserManager<ApplicationUser>,
                 TeacherAccess, Task<TIntermediate>> action,
            Func<TIntermediate, TResult> resultSelector,
            CancellationToken cancellationToken)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();

            var db = scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

            var users = scope.ServiceProvider
                .GetRequiredService<UserManager<ApplicationUser>>();

            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var access = await RequireTeacherAsync(
                actor, classOfferingId, db, users, cancellationToken);

            try
            {
                var result = await action(db, users, access);

                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                return resultSelector(result);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                throw new InvalidOperationException(
                    "The configuration was changed by another operation. Refresh and try again.",
                    ex);
            }
        }
    }
}
