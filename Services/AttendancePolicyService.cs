using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using GradeProgressMonitoring.Data;
using GradeProgressMonitoring.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GradeProgressMonitoring.Services
{
    public sealed class AttendancePolicyService
    {
        private readonly IServiceScopeFactory _scopeFactory;

        public AttendancePolicyService(IServiceScopeFactory scopeFactory)
        {
            _scopeFactory = scopeFactory;
        }

        // The form contains policy rules only, never actor IDs or lifecycle fields.
        public sealed class PolicyForm
        {
            [Required, MaxLength(150)]
            public string Name { get; set; } = string.Empty;

            [Required, MaxLength(1000)]
            public string PolicyReference { get; set; } = string.Empty;

            [Required, MaxLength(40)]
            public string Version { get; set; } = string.Empty;

            [EnumDataType(typeof(AttendanceCountingBasis))]
            public AttendanceCountingBasis CountingBasis { get; set; }

            [EnumDataType(typeof(AttendanceCountingMethod))]
            public AttendanceCountingMethod CountingMethod { get; set; }
                = AttendanceCountingMethod.Accumulated;

            [EnumDataType(typeof(AttendanceThresholdUnit))]
            public AttendanceThresholdUnit ThresholdUnit { get; set; }

            [Range(typeof(decimal), "0.01", "100000")]
            public decimal AbsenceWarningThreshold { get; set; }

            [Range(typeof(decimal), "0.01", "100000")]
            public decimal AbsenceDropReviewThreshold { get; set; }

            public bool DropReviewWhenExceeded { get; set; }

            [Range(1, 10000)]
            public int? LateArrivalsPerAbsence { get; set; }

            [Range(typeof(decimal), "0.01", "100000")]
            public decimal? AbsenceUnitsPerLateGroup { get; set; }

            [Range(1, 10000)]
            public int? LateWarningThreshold { get; set; }

            [Range(1, 10000)]
            public int? LateDropReviewThreshold { get; set; }

            [EnumDataType(typeof(ExcusedAbsenceTreatment))]
            public ExcusedAbsenceTreatment ExcusedAbsences { get; set; }

            public static PolicyForm From(AttendancePolicy p)
            {
                return new PolicyForm
                {
                    Name = p.Name,
                    PolicyReference = p.PolicyReference,
                    Version = p.Version,
                    CountingBasis = p.CountingBasis,
                    CountingMethod = p.CountingMethod,
                    ThresholdUnit = p.ThresholdUnit,
                    AbsenceWarningThreshold = p.AbsenceWarningThreshold,
                    AbsenceDropReviewThreshold = p.AbsenceDropReviewThreshold,
                    DropReviewWhenExceeded = p.DropReviewWhenExceeded,
                    LateArrivalsPerAbsence = p.LateArrivalsPerAbsence,
                    AbsenceUnitsPerLateGroup = p.AbsenceUnitsPerLateGroup,
                    LateWarningThreshold = p.LateWarningThreshold,
                    LateDropReviewThreshold = p.LateDropReviewThreshold,
                    ExcusedAbsences = p.ExcusedAbsences
                };
            }
        }

        public sealed record PolicyRow(
            AttendancePolicy Policy, int AssignedClassCount)
        {
            public bool IsDraft => Policy.PublishedAtUtc is null;
            public bool IsActive => Policy.PublishedAtUtc is not null &&
                                    Policy.RetiredAtUtc is null;
        }

        public sealed record ClassOption(
            int Id, string SubjectCode, string SubjectTitle,
            string Section, string SchoolYear, string Term, string TeacherName);

        public sealed record AssignmentRow(
            int ClassOfferingId, int AttendancePolicyId,
            string PolicyName, string PolicyVersion,
            string AssignedBy, DateTime AssignedAtUtc);

        public sealed record PolicyChangeRow(
            int Id, int ClassOfferingId, string PreviousPolicyName, string PreviousVersion,
            string NewPolicyName, string NewVersion, string PreviousAssignedBy,
            DateTime PreviousAssignedAtUtc, string ChangedBy, DateTime ChangedAtUtc, string Reason);

        public sealed record ManagementData(
            IReadOnlyList<PolicyRow> Policies,
            IReadOnlyList<ClassOption> Classes,
            IReadOnlyList<AssignmentRow> Assignments,
            IReadOnlyList<PolicyChangeRow> PolicyChanges);

        // ==================================================
        // LOAD ADMIN MANAGEMENT DATA
        // ==================================================

        public async Task<ManagementData> GetManagementDataAsync(
            ClaimsPrincipal actor,
            CancellationToken cancellationToken = default)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            await RequireAdminAsync(actor, users);

            var policies = await db.AttendancePolicies
                .AsNoTracking()
                .OrderBy(p => p.Name)
                .ThenByDescending(p => p.CreatedAtUtc)
                .ToListAsync(cancellationToken);

            var classes = await db.ClassOfferings
                .AsNoTracking()
                .OrderByDescending(c => c.SchoolYear)
                .ThenBy(c => c.Term)
                .ThenBy(c => c.SubjectCode)
                .ThenBy(c => c.CourseYearSection)
                .Select(c => new ClassOption(
                    c.ClassOfferingId,
                    c.SubjectCode,
                    c.SubjectTitle,
                    c.CourseYearSection,
                    c.SchoolYear,
                    c.Term,
                    c.TeacherProfile == null
                        ? "Unassigned"
                        : c.TeacherProfile.FullName))
                .ToListAsync(cancellationToken);

            var assignments = await db.ClassAttendancePolicies
                .AsNoTracking()
                .OrderByDescending(a => a.AssignedAtUtc)
                .Select(a => new AssignmentRow(
                    a.ClassOfferingId,
                    a.AttendancePolicyId,
                    a.AttendancePolicy.Name,
                    a.AttendancePolicy.Version,
                    a.AssignedByUser.UserName ?? a.AssignedByUserId,
                    a.AssignedAtUtc))
                .ToListAsync(cancellationToken);

            var counts = assignments
                .GroupBy(a => a.AttendancePolicyId)
                .ToDictionary(g => g.Key, g => g.Count());

            var rows = policies.Select(p => new PolicyRow(
                p, counts.GetValueOrDefault(p.Id))).ToList();

            var changes = await db.ClassAttendancePolicyChanges.AsNoTracking()
                .OrderByDescending(h => h.ChangedAtUtc)
                .Select(h => new PolicyChangeRow(h.Id, h.ClassOfferingId,
                    h.PreviousPolicy.Name, h.PreviousPolicy.Version,
                    h.NewPolicy.Name, h.NewPolicy.Version,
                    h.PreviousAssignedByUser.UserName ?? h.PreviousAssignedByUserId,
                    h.PreviousAssignedAtUtc,
                    h.ChangedByUser.UserName ?? h.ChangedByUserId,
                    h.ChangedAtUtc, h.Reason))
                .ToListAsync(cancellationToken);

            return new ManagementData(rows, classes, assignments, changes);
        }

        // ==================================================
        // CREATE OR UPDATE A DRAFT
        // ==================================================

        public async Task<int> SaveDraftAsync(
            ClaimsPrincipal actor,
            int? policyId,
            PolicyForm form,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(form);

            var saved = await RunAdminWriteAsync(
                actor,
                async (db, admin) =>
                {
                    AttendancePolicy policy;

                    if (policyId.HasValue)
                    {
                        policy = await FindPolicyAsync(
                            db, policyId.Value, cancellationToken);

                        if (policy.PublishedAtUtc.HasValue ||
                            policy.RetiredAtUtc.HasValue)
                            throw new InvalidOperationException(
                                "Published or retired policies cannot be edited. " +
                                "Create a new version instead.");
                    }
                    else
                    {
                        policy = new AttendancePolicy
                        {
                            CreatedByUserId = admin.Id,
                            CreatedAtUtc = DateTime.UtcNow
                        };
                        db.AttendancePolicies.Add(policy);
                    }

                    // Copy only editable policy rules.
                    policy.Name = (form.Name ?? string.Empty).Trim();
                    policy.PolicyReference = (form.PolicyReference ?? string.Empty).Trim();
                    policy.Version = (form.Version ?? string.Empty).Trim();
                    policy.CountingBasis = form.CountingBasis;
                    policy.CountingMethod = form.CountingMethod;
                    policy.ThresholdUnit = form.ThresholdUnit;
                    policy.AbsenceWarningThreshold = form.AbsenceWarningThreshold;
                    policy.AbsenceDropReviewThreshold = form.AbsenceDropReviewThreshold;
                    policy.DropReviewWhenExceeded = form.DropReviewWhenExceeded;
                    policy.LateArrivalsPerAbsence = form.LateArrivalsPerAbsence;
                    policy.AbsenceUnitsPerLateGroup = form.AbsenceUnitsPerLateGroup;
                    policy.LateWarningThreshold = form.LateWarningThreshold;
                    policy.LateDropReviewThreshold = form.LateDropReviewThreshold;
                    policy.ExcusedAbsences = form.ExcusedAbsences;

                    ValidatePolicy(policy);

                    var normalizedName = policy.Name.ToUpperInvariant();
                    var normalizedVersion = policy.Version.ToUpperInvariant();
                    var currentId = policyId ?? 0;

                    if (await db.AttendancePolicies.AnyAsync(
                        p => p.Id != currentId &&
                             p.Name.ToUpper() == normalizedName &&
                             p.Version.ToUpper() == normalizedVersion,
                        cancellationToken))
                    {
                        throw new InvalidOperationException(
                            "An attendance policy with this name and version already exists.");
                    }

                    return policy;
                },
                cancellationToken);

            return saved.Id;
        }

        // ==================================================
        // PUBLISH AND RETIRE POLICY VERSIONS
        // ==================================================

        public Task<int> PublishAsync(
            ClaimsPrincipal actor,
            int policyId,
            CancellationToken cancellationToken = default)
        {
            return RunAdminWriteAsync(
                actor,
                async (db, admin) =>
                {
                    var policy = await FindPolicyAsync(db, policyId, cancellationToken);

                    if (policy.PublishedAtUtc.HasValue || policy.RetiredAtUtc.HasValue)
                        throw new InvalidOperationException(
                            "Only an unpublished draft can be published.");

                    ValidatePolicy(policy);

                    policy.PublishedByUserId = admin.Id;
                    policy.PublishedAtUtc = DateTime.UtcNow;

                    return policy.Id;
                },
                cancellationToken);
        }

        public Task<int> RetireAsync(
            ClaimsPrincipal actor,
            int policyId,
            CancellationToken cancellationToken = default)
        {
            return RunAdminWriteAsync(
                actor,
                async (db, admin) =>
                {
                    var policy = await FindPolicyAsync(db, policyId, cancellationToken);

                    if (!policy.PublishedAtUtc.HasValue || policy.RetiredAtUtc.HasValue)
                        throw new InvalidOperationException(
                            "Only an active published policy can be retired.");

                    // Existing class assignments remain unchanged.
                    policy.RetiredByUserId = admin.Id;
                    policy.RetiredAtUtc = DateTime.UtcNow;

                    return policy.Id;
                },
                cancellationToken);
        }

        // ==================================================
        // ASSIGN A PUBLISHED POLICY TO A CLASS OFFERING
        // ==================================================

        public Task<int> AssignAsync(
            ClaimsPrincipal actor,
            int classOfferingId,
            int attendancePolicyId,
            CancellationToken cancellationToken = default)
        {
            return RunAdminWriteAsync(
                actor,
                async (db, admin) =>
                {
                    if (!await db.ClassOfferings.AnyAsync(
                        c => c.ClassOfferingId == classOfferingId,
                        cancellationToken))
                    {
                        throw new InvalidOperationException("Class offering not found.");
                    }

                    var policy = await FindPolicyAsync(
                        db, attendancePolicyId, cancellationToken);

                    if (!policy.PublishedAtUtc.HasValue || policy.RetiredAtUtc.HasValue)
                        throw new InvalidOperationException(
                            "Only active published attendance policies can be assigned.");

                    if (await db.ClassAttendancePolicies.AnyAsync(
                        a => a.ClassOfferingId == classOfferingId,
                        cancellationToken))
                    {
                        throw new InvalidOperationException(
                            "This class already has an assigned attendance policy. " +
                            "The assigned version must be preserved.");
                    }

                    db.ClassAttendancePolicies.Add(new ClassAttendancePolicy
                    {
                        ClassOfferingId = classOfferingId,
                        AttendancePolicyId = attendancePolicyId,
                        AssignedByUserId = admin.Id,
                        AssignedAtUtc = DateTime.UtcNow
                    });

                    return classOfferingId;
                },
                cancellationToken);
        }

        // Replace a class's current version only after administrator approval.
        // Recorded attendance is retained; monitoring is recomputed using the new
        // approved policy for the whole class history.
        public Task<int> ChangeAssignedVersionAsync(ClaimsPrincipal actor,
            int classOfferingId, int newPolicyId, int expectedPolicyId,
            DateTime expectedAssignedAtUtc, string reason,
            CancellationToken cancellationToken = default)
        {
            return RunAdminWriteAsync(actor, async (db, admin) =>
            {
                reason = (reason ?? "").Trim();
                if (string.IsNullOrWhiteSpace(reason) || reason.Length > 1000)
                    throw new InvalidOperationException("Enter a policy revision reason (up to 1000 characters).");

                var assignment = await db.ClassAttendancePolicies
                    .Include(a => a.AttendancePolicy)
                    .SingleOrDefaultAsync(a => a.ClassOfferingId == classOfferingId, cancellationToken);
                if (assignment is null)
                    throw new InvalidOperationException("This class has no existing attendance policy.");
                if (assignment.AttendancePolicyId != expectedPolicyId ||
                    assignment.AssignedAtUtc != expectedAssignedAtUtc)
                    throw new InvalidOperationException("The assigned policy changed. Refresh and try again.");

                var replacement = await FindPolicyAsync(db, newPolicyId, cancellationToken);
                if (replacement.PublishedAtUtc is null || replacement.RetiredAtUtc.HasValue ||
                    replacement.Id == assignment.AttendancePolicyId ||
                    !string.Equals(replacement.Name, assignment.AttendancePolicy.Name, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException(
                        "Select a different active published version of the same attendance policy.");
                ValidatePolicy(replacement);

                var now = DateTime.UtcNow;
                if (now <= assignment.AssignedAtUtc)
                    throw new InvalidOperationException("The revision date must follow the previous assignment date.");

                db.ClassAttendancePolicyChanges.Add(new ClassAttendancePolicyChange
                {
                    ClassOfferingId = classOfferingId,
                    PreviousPolicyId = assignment.AttendancePolicyId,
                    NewPolicyId = replacement.Id,
                    PreviousAssignedByUserId = assignment.AssignedByUserId,
                    PreviousAssignedAtUtc = assignment.AssignedAtUtc,
                    ChangedByUserId = admin.Id,
                    ChangedAtUtc = now,
                    Reason = reason
                });
                assignment.AttendancePolicyId = replacement.Id;
                assignment.AttendancePolicy = replacement;
                assignment.AssignedByUserId = admin.Id;
                assignment.AssignedAtUtc = now;
                db.AuthorizeAttendancePolicyChange(classOfferingId);
                return classOfferingId;
            }, cancellationToken);
        }

        // ==================================================
        // VALIDATION AND AUTHORIZATION HELPERS
        // ==================================================

        private static async Task<AttendancePolicy> FindPolicyAsync(
            ApplicationDbContext db,
            int id,
            CancellationToken cancellationToken)
        {
            return await db.AttendancePolicies.SingleOrDefaultAsync(
                p => p.Id == id, cancellationToken)
                ?? throw new InvalidOperationException("Attendance policy not found.");
        }

        private static void ValidatePolicy(AttendancePolicy policy)
        {
            var results = new List<ValidationResult>();

            if (!Validator.TryValidateObject(
                policy, new ValidationContext(policy), results, true))
            {
                throw new InvalidOperationException(
                    string.Join(" ", results.Select(r => r.ErrorMessage)));
            }

            if (decimal.Round(policy.AbsenceWarningThreshold, 2)
                    != policy.AbsenceWarningThreshold ||
                decimal.Round(policy.AbsenceDropReviewThreshold, 2)
                    != policy.AbsenceDropReviewThreshold ||
                (policy.AbsenceUnitsPerLateGroup is decimal units &&
                    decimal.Round(units, 2) != units))
            {
                throw new InvalidOperationException(
                    "Attendance policy thresholds and conversion units " +
                    "support up to two decimal places.");
            }
        }

        private static async Task<ApplicationUser> RequireAdminAsync(
            ClaimsPrincipal actor,
            UserManager<ApplicationUser> users)
        {
            if (actor?.Identity?.IsAuthenticated != true ||
                !actor.IsInRole("Admin"))
                throw new UnauthorizedAccessException(
                    "Administrator authorization is required.");

            var userId = users.GetUserId(actor);
            if (string.IsNullOrWhiteSpace(userId))
                throw new UnauthorizedAccessException(
                    "Administrator account could not be identified.");

            var user = await users.FindByIdAsync(userId);

            if (user is null ||
                !await users.IsInRoleAsync(user, "Admin") ||
                (users.SupportsUserLockout && await users.IsLockedOutAsync(user)))
            {
                throw new UnauthorizedAccessException(
                    "Administrator privileges are no longer active.");
            }

            return user;
        }

        // Use a fresh scoped context and one transaction for each write.
        private async Task<T> RunAdminWriteAsync<T>(
            ClaimsPrincipal actor,
            Func<ApplicationDbContext, ApplicationUser, Task<T>> action,
            CancellationToken cancellationToken)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var admin = await RequireAdminAsync(actor, users);
            var result = await action(db, admin);

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                throw new InvalidOperationException(
                    "The record changed during this operation. Refresh and try again.", ex);
            }

            return result;
        }
    }
}
