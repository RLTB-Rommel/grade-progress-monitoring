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
    public sealed class GradingConfigurationReviewService
    {
        private const string TeacherRole = "Teacher";
        private const string DepartmentHeadRole = "DepartmentHead";
        private const string CollegeSecretaryRole = "CollegeSecretary";

        private readonly IServiceScopeFactory _scopeFactory;

        public GradingConfigurationReviewService(
            IServiceScopeFactory scopeFactory)
        {
            _scopeFactory = scopeFactory;
        }

        // These are review actions, not arbitrary revision statuses.
        public enum ReviewDecision
        {
            Approve = 1,
            Return = 2,
            Reject = 3
        }

        public const string ResponsibilityAcknowledgement =
            "I have reviewed the submitted grading configuration and its " +
            "justification, where applicable. I acknowledge shared responsibility " +
            "for the approved grading provisions and their effect on student " +
            "grade computation. Approval does not itself activate the configuration.";

        public sealed record ReviewerInfo(
            string FullName,
            string Role,
            string ScopeName,
            int DesignationId);

        public sealed record RequestSummary(
            int RevisionId,
            int ClassOfferingId,
            int RevisionNumber,
            string SubjectCode,
            string SubjectTitle,
            string Section,
            ClassType ClassType,
            string Term,
            string SchoolYear,
            string TeacherName,
            string DepartmentName,
            string CollegeName,
            string? ChangeJustification,
            DateTime? SubmittedAtUtc,
            DateTime? UpdatedAtUtc);

        public sealed record ReviewHistoryRow(
            int RevisionId,
            int RevisionNumber,
            string SubjectCode,
            string SubjectTitle,
            string Section,
            string TeacherName,
            GradingConfigurationStatus CurrentStatus,
            DateTime? ReviewedAtUtc,
            string? ReviewRemarks,
            bool ResponsibilityAcknowledged,
            string? ResponsibilityStatement);

        public sealed record ReviewQueueData(
            ReviewerInfo Reviewer,
            IReadOnlyList<RequestSummary> PendingRequests,
            IReadOnlyList<ReviewHistoryRow> RecentDecisions);

        public sealed record ReviewRequestData(
            ReviewerInfo Reviewer,
            RequestSummary Request,
            GradingConfigurationDefinition ProposedConfiguration,
            int? ActiveRevisionNumber,
            GradingConfigurationDefinition? ActiveConfiguration,
            string? PreviousReviewRemarks,
            bool HasScoreRecords,
            IReadOnlyList<string> ProtectionViolations);

        public sealed record ReviewResult(
            int RevisionId,
            GradingConfigurationStatus Status);

        private sealed record ReviewerAccess(
            string UserId,
            int CollegeId,
            int? DepartmentId,
            ReviewerInfo Info);

        // ==================================================
        // LOAD THE AUTHORIZED REVIEW QUEUE
        // ==================================================

        public async Task<ReviewQueueData> GetReviewQueueAsync(
            ClaimsPrincipal actor,
            CancellationToken cancellationToken = default)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();

            var db = scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

            var users = scope.ServiceProvider
                .GetRequiredService<UserManager<ApplicationUser>>();

            var access = await RequireReviewerAsync(
                actor, db, users, cancellationToken);

            // Restrict the actual database query to independently
            // reviewable pending requests inside the current jurisdiction.
            var pending = await AuthorizedPendingRequests(db, access)
                .AsNoTracking()
                .OrderBy(r => r.SubmittedAtUtc)
                .ThenBy(r => r.Id)
                .Select(r => new RequestSummary(
                    r.Id,
                    r.ClassOfferingId,
                    r.RevisionNumber,
                    r.ClassOffering.SubjectCode,
                    r.ClassOffering.SubjectTitle,
                    r.ClassOffering.CourseYearSection,
                    r.ClassOffering.ClassType,
                    r.ClassOffering.Term,
                    r.ClassOffering.SchoolYear,
                    r.ClassOffering.TeacherProfile!.FullName,
                    r.Department.Name,
                    r.Department.College.Name,
                    r.ChangeJustification,
                    r.SubmittedAtUtc,
                    r.UpdatedAtUtc))
                .ToListAsync(cancellationToken);

            // Show the reviewer's most recent decisions in their
            // current scope. Approval history remains on the revision.
            var historyQuery = db.GradingConfigurationRevisions
                .AsNoTracking()
                .Where(r =>
                    r.ReviewedByUserId == access.UserId &&
                    r.ReviewedAtUtc != null &&
                    r.Department.CollegeId == access.CollegeId);

            if (access.DepartmentId.HasValue)
            {
                var departmentId = access.DepartmentId.Value;

                historyQuery = historyQuery.Where(r =>
                    r.DepartmentId == departmentId);
            }

            var history = await historyQuery
                .OrderByDescending(r => r.ReviewedAtUtc)
                .ThenByDescending(r => r.Id)
                .Take(100)
                .Select(r => new ReviewHistoryRow(
                    r.Id,
                    r.RevisionNumber,
                    r.ClassOffering.SubjectCode,
                    r.ClassOffering.SubjectTitle,
                    r.ClassOffering.CourseYearSection,
                    r.SubmittedByUser == null
                        ? "Unavailable"
                        : (r.SubmittedByUser.TeacherProfile != null
                            ? r.SubmittedByUser.TeacherProfile.FullName
                            : (r.SubmittedByUser.UserName ?? "Unavailable")),
                    r.Status,
                    r.ReviewedAtUtc,
                    r.ReviewRemarks,
                    r.ResponsibilityAcknowledged,
                    r.ResponsibilityStatement))
                .ToListAsync(cancellationToken);

            return new ReviewQueueData(access.Info, pending, history);
        }

        // ==================================================
        // LOAD AN INDIVIDUAL REQUEST FOR REVIEW
        // ==================================================

        public async Task<ReviewRequestData> GetReviewRequestAsync(
            ClaimsPrincipal actor,
            int revisionId,
            CancellationToken cancellationToken = default)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();

            var db = scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

            var users = scope.ServiceProvider
                .GetRequiredService<UserManager<ApplicationUser>>();

            var access = await RequireReviewerAsync(
                actor, db, users, cancellationToken);

            var revision = await AuthorizedPendingRequests(db, access)
                .AsNoTracking()
                .Include(r => r.ClassOffering)
                    .ThenInclude(o => o.TeacherProfile)
                .Include(r => r.Department)
                    .ThenInclude(d => d.College)
                .SingleOrDefaultAsync(r => r.Id == revisionId, cancellationToken);

            if (revision is null)
                throw new UnauthorizedAccessException(
                    "This pending configuration is unavailable to your review account.");

            var proposal = ReadConfiguration(revision.ConfigurationJson);

            // A new proposal must not be confused with the currently
            // active, locked configuration used for grade computation.
            var active = await db.GradingConfigurationRevisions
                .AsNoTracking()
                .SingleOrDefaultAsync(r =>
                    r.ClassOfferingId == revision.ClassOfferingId &&
                    r.Status == GradingConfigurationStatus.Locked,
                    cancellationToken);

            var activeConfiguration = active is null
                ? null
                : ReadConfiguration(active.ConfigurationJson);

            string? previousReviewRemarks = null;

            if (revision.PreviousRevisionId.HasValue)
            {
                var previousId = revision.PreviousRevisionId.Value;

                previousReviewRemarks = await db.GradingConfigurationRevisions
                    .AsNoTracking()
                    .Where(r =>
                        r.Id == previousId &&
                        r.ClassOfferingId == revision.ClassOfferingId)
                    .Select(r => r.ReviewRemarks)
                    .SingleOrDefaultAsync(cancellationToken);
            }

            var protection = await GradingConfigurationProtection.AssessAsync(
                db, revision.ClassOfferingId, proposal, cancellationToken);

            return new ReviewRequestData(
                access.Info,
                ToSummary(revision),
                proposal,
                active?.RevisionNumber,
                activeConfiguration,
                previousReviewRemarks,
                protection.HasGradingEvidence,
                protection.Violations);
        }

        // ==================================================
        // APPROVE, RETURN OR REJECT A PENDING REVISION
        // ==================================================

        public async Task<ReviewResult> ReviewAsync(
            ClaimsPrincipal actor,
            int revisionId,
            DateTime? expectedUpdatedAtUtc,
            ReviewDecision decision,
            string? reviewRemarks,
            bool responsibilityAcknowledged,
            CancellationToken cancellationToken = default)
        {
            var newStatus = decision switch
            {
                ReviewDecision.Approve => GradingConfigurationStatus.Approved,
                ReviewDecision.Return => GradingConfigurationStatus.Returned,
                ReviewDecision.Reject => GradingConfigurationStatus.Rejected,
                _ => throw new InvalidOperationException("Select a valid review decision.")
            };

            reviewRemarks = NormalizeRemarks(reviewRemarks);

            if (decision == ReviewDecision.Approve &&
                !responsibilityAcknowledged)
                throw new InvalidOperationException(
                    "You must acknowledge shared responsibility before approving.");

            if (decision != ReviewDecision.Approve &&
                string.IsNullOrWhiteSpace(reviewRemarks))
                throw new InvalidOperationException(
                    "Review remarks are required when returning or rejecting a configuration.");

            await using var scope = _scopeFactory.CreateAsyncScope();

            var db = scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

            var users = scope.ServiceProvider
                .GetRequiredService<UserManager<ApplicationUser>>();

            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            // Recheck role, appointment, teacher status, current ownership
            // and routing INSIDE the database transaction.
            var access = await RequireReviewerAsync(
                actor, db, users, cancellationToken);

            var revision = await AuthorizedPendingRequests(db, access)
                .SingleOrDefaultAsync(r => r.Id == revisionId, cancellationToken);

            if (revision is null)
                throw new UnauthorizedAccessException(
                    "This request is no longer pending or available to your review account.");

            if (revision.UpdatedAtUtc != expectedUpdatedAtUtc)
                throw new InvalidOperationException(
                    "The configuration has changed. Refresh the review page.");

            // Redundant explicit check to prevent a conflicted review.
            if (revision.CreatedByUserId == access.UserId ||
                revision.SubmittedByUserId == access.UserId)
                throw new UnauthorizedAccessException(
                    "You cannot review your own grading configuration.");

            // Before approving, revalidate exactly the saved submission.
            // A returned/rejected request may instead identify invalid rules.
            if (decision == ReviewDecision.Approve)
            {
                var proposal = ReadConfiguration(revision.ConfigurationJson);
                var protection = await GradingConfigurationProtection.AssessAsync(
                    db, revision.ClassOfferingId, proposal, cancellationToken);
                protection.ThrowIfProhibited();

                if (protection.HasGradingEvidence)
                    throw new InvalidOperationException(
                        "Existing student assessment records require a grade-impact " +
                        "assessment before approval. This workflow is not yet available.");
            }

            var now = NextTimestamp(revision);

            revision.Status = newStatus;
            revision.ReviewedByUserId = access.UserId;
            revision.ReviewedAtUtc = now;
            revision.ReviewRemarks = reviewRemarks;
            revision.UpdatedAtUtc = now;

            if (decision == ReviewDecision.Approve)
            {
                revision.ResponsibilityAcknowledged = true;

                // Existing fields preserve the approval acknowledgement,
                // the acting role and the historical designation reference.
                // The statement is created on the server, never supplied by the UI.
                revision.ResponsibilityStatement =
                    BuildResponsibilityStatement(access);
            }
            else
            {
                revision.ResponsibilityAcknowledged = false;
                revision.ResponsibilityStatement = null;
            }

            // IMPORTANT:
            // Review does not change the submitted configuration JSON.
            // Review does not create components, alter scores, record
            // presentation to students or activate a configuration.

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                throw new InvalidOperationException(
                    "Another operation has already changed this request. Refresh and try again.",
                    ex);
            }

            return new ReviewResult(revision.Id, revision.Status);
        }

        // ==================================================
        // ENFORCE THE INDEPENDENT REVIEW ROUTE
        // ==================================================

        private static IQueryable<GradingConfigurationRevision>
            AuthorizedPendingRequests(
                ApplicationDbContext db,
                ReviewerAccess access)
        {
            var query = db.GradingConfigurationRevisions.Where(r =>
                r.Status == GradingConfigurationStatus.PendingApproval &&
                r.SubmittedByUserId != null &&
                r.SubmittedAtUtc != null &&
                r.UpdatedAtUtc != null &&
                r.CreatedByUserId == r.SubmittedByUserId &&
                r.CreatedByUserId != access.UserId &&
                r.SubmittedByUserId != access.UserId &&
                r.ReviewedByUserId == null &&
                r.ReviewedAtUtc == null &&
                !r.ResponsibilityAcknowledged &&
                r.ResponsibilityStatement == null &&
                r.PresentedAtUtc == null &&
                r.ActivatedAtUtc == null &&
                r.LockedAtUtc == null &&
                r.SupersededAtUtc == null &&

                // The submitted class must still belong to the
                // approved teacher in the revision's own department.
                r.ClassOffering.TeacherProfile != null &&
                r.ClassOffering.TeacherProfile.UserId == r.SubmittedByUserId &&
                r.ClassOffering.TeacherProfile.ApprovalStatus ==
                    TeacherApprovalStatus.Approved &&
                r.ClassOffering.TeacherProfile.DepartmentId == r.DepartmentId &&

                r.Department.IsActive &&
                r.Department.College.IsActive &&
                r.Department.CollegeId == access.CollegeId &&

                // Require the submitter to retain the Teacher role.
                db.UserRoles.Any(ur =>
                    ur.UserId == r.SubmittedByUserId &&
                    db.Roles.Any(role =>
                        role.Id == ur.RoleId &&
                        role.Name == TeacherRole)) &&

                // Reject stale or inconsistent pending requests.
                !db.GradingConfigurationRevisions.Any(other =>
                    other.ClassOfferingId == r.ClassOfferingId &&
                    other.RevisionNumber > r.RevisionNumber));

            if (access.Info.Role == DepartmentHeadRole)
            {
                // The current Department Head may review requests
                // from other teachers in their own department only.
                var departmentId = access.DepartmentId!.Value;

                return query.Where(r => r.DepartmentId == departmentId);
            }

            if (access.Info.Role == CollegeSecretaryRole)
            {
                // The College Secretary may review only the request
                // of the current Department Head of a department in
                // the secretary's college, not ordinary teacher requests.
                return query.Where(r =>
                    db.DepartmentHeadAssignments.Any(a =>
                        a.DepartmentId == r.DepartmentId &&
                        a.UserId == r.SubmittedByUserId &&
                        a.EndedAtUtc == null));
            }

            // No implicit Admin fallback or unrestricted reviewer.
            throw new UnauthorizedAccessException(
                "An active independent reviewer designation is required.");
        }

        // ==================================================
        // VERIFY ROLE AND DESIGNATION AGAINST CURRENT DATA
        // ==================================================

        private static async Task<ReviewerAccess> RequireReviewerAsync(
            ClaimsPrincipal actor,
            ApplicationDbContext db,
            UserManager<ApplicationUser> users,
            CancellationToken cancellationToken)
        {
            var userId = actor.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (string.IsNullOrWhiteSpace(userId) ||
                actor.Identity?.IsAuthenticated != true ||
                !actor.IsInRole(TeacherRole) ||
                (!actor.IsInRole(DepartmentHeadRole) &&
                 !actor.IsInRole(CollegeSecretaryRole)))
                throw new UnauthorizedAccessException(
                    "An authorized Department Head or College Secretary account is required.");

            var account = await users.FindByIdAsync(userId);

            if (account is null ||
                !await users.IsInRoleAsync(account, TeacherRole) ||
                (users.SupportsUserLockout && await users.IsLockedOutAsync(account)))
                throw new UnauthorizedAccessException(
                    "This review account is not active.");

            var teacher = await db.TeacherProfiles
                .AsNoTracking()
                .Include(t => t.Department)
                    .ThenInclude(d => d.College)
                .SingleOrDefaultAsync(t =>
                    t.UserId == userId &&
                    t.ApprovalStatus == TeacherApprovalStatus.Approved &&
                    t.Department.IsActive &&
                    t.Department.College.IsActive,
                    cancellationToken);

            if (teacher is null)
                throw new UnauthorizedAccessException(
                    "An approved teacher profile and active affiliation are required.");

            var head = await db.DepartmentHeadAssignments
                .AsNoTracking()
                .SingleOrDefaultAsync(a =>
                    a.UserId == userId &&
                    a.EndedAtUtc == null,
                    cancellationToken);

            var secretary = await db.CollegeSecretaryAssignments
                .AsNoTracking()
                .SingleOrDefaultAsync(a =>
                    a.UserId == userId &&
                    a.EndedAtUtc == null,
                    cancellationToken);

            // Fail closed if inconsistent designations are found.
            if (head is not null && secretary is not null)
                throw new UnauthorizedAccessException(
                    "Conflicting reviewer designations require administrative resolution.");

            if (head is not null)
            {
                if (head.DepartmentId != teacher.DepartmentId ||
                    head.AssignedAtUtc > DateTime.UtcNow ||
                    !actor.IsInRole(DepartmentHeadRole) ||
                    !await users.IsInRoleAsync(account, DepartmentHeadRole))
                    throw new UnauthorizedAccessException(
                        "Your Department Head designation is no longer valid.");

                return new ReviewerAccess(
                    userId,
                    teacher.Department.CollegeId,
                    head.DepartmentId,
                    new ReviewerInfo(
                        teacher.FullName,
                        DepartmentHeadRole,
                        teacher.Department.Name,
                        head.Id));
            }

            if (secretary is not null)
            {
                if (secretary.CollegeId != teacher.Department.CollegeId ||
                    secretary.AssignedAtUtc > DateTime.UtcNow ||
                    !actor.IsInRole(CollegeSecretaryRole) ||
                    !await users.IsInRoleAsync(account, CollegeSecretaryRole))
                    throw new UnauthorizedAccessException(
                        "Your College Secretary designation is no longer valid.");

                return new ReviewerAccess(
                    userId,
                    secretary.CollegeId,
                    null,
                    new ReviewerInfo(
                        teacher.FullName,
                        CollegeSecretaryRole,
                        teacher.Department.College.Name,
                        secretary.Id));
            }

            throw new UnauthorizedAccessException(
                "No active Department Head or College Secretary designation was found.");
        }

        // ==================================================
        // RECORD THE APPROVAL ACKNOWLEDGEMENT
        // ==================================================

        private static string BuildResponsibilityStatement(ReviewerAccess access)
        {
            var role = access.Info.Role == DepartmentHeadRole
                ? "Department Head"
                : "College Secretary (representing the College Dean)";

            return
                $"Review capacity: {role}. " +
                $"Designation record ID: {access.Info.DesignationId}. " +
                ResponsibilityAcknowledgement;
        }

        private static string? NormalizeRemarks(string? value)
        {
            value = value?.Trim();

            if (string.IsNullOrWhiteSpace(value))
                return null;

            if (value.Length > 4000)
                throw new InvalidOperationException(
                    "Review remarks cannot exceed 4000 characters.");

            return value;
        }

        private static DateTime NextTimestamp(GradingConfigurationRevision revision)
        {
            var previous = revision.UpdatedAtUtc ?? revision.CreatedAtUtc;
            var now = DateTime.UtcNow;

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
                    "The stored grading configuration is invalid and requires review.",
                    ex);
            }

            GradingConfigurationRules.ValidateOrThrow(definition);

            return definition!;
        }

        private static RequestSummary ToSummary(
            GradingConfigurationRevision revision)
        {
            var offering = revision.ClassOffering;

            return new RequestSummary(
                revision.Id,
                revision.ClassOfferingId,
                revision.RevisionNumber,
                offering.SubjectCode,
                offering.SubjectTitle,
                offering.CourseYearSection,
                offering.ClassType,
                offering.Term,
                offering.SchoolYear,
                offering.TeacherProfile?.FullName ?? "Unassigned",
                revision.Department.Name,
                revision.Department.College.Name,
                revision.ChangeJustification,
                revision.SubmittedAtUtc,
                revision.UpdatedAtUtc);
        }

    }
}
