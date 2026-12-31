using System;
using System.Collections.Generic;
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
    public sealed class CollegeSecretaryAssignmentService
    {
        public const string CollegeSecretaryRole = "CollegeSecretary";

        private const string AdminRole = "Admin";

        private const string TeacherRole = "Teacher";

        private readonly IServiceScopeFactory _scopeFactory;


        public CollegeSecretaryAssignmentService(
            IServiceScopeFactory scopeFactory)
        {
            _scopeFactory = scopeFactory;
        }


        // ==================================================
        // DATA RETURNED TO THE ADMIN MANAGEMENT PAGE
        // ==================================================

        public sealed record CollegeOption(
            int Id,
            string Code,
            string Name,
            bool IsActive);

        public sealed record TeacherOption(
            int Id,
            int CollegeId,
            int DepartmentId,
            string DepartmentName,
            string FullName,
            string? Email);

        public sealed record AssignmentRow(
            int Id,
            int CollegeId,
            string UserId,
            string TeacherName,
            string? Email,
            string AssignedBy,
            DateTime AssignedAtUtc,
            string? EndedBy,
            DateTime? EndedAtUtc,
            string? EndReason)
        {
            public bool IsActive => EndedAtUtc is null;
        }

        public sealed record ManagementData(
            IReadOnlyList<CollegeOption> Colleges,
            IReadOnlyList<TeacherOption> Teachers,
            IReadOnlyList<AssignmentRow> Assignments);


        // ==================================================
        // LOAD MANAGEMENT DATA
        // ==================================================

        public async Task<ManagementData> GetManagementDataAsync(
            ClaimsPrincipal actor,
            CancellationToken cancellationToken = default)
        {
            await using var scope =
                _scopeFactory.CreateAsyncScope();

            var db = scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

            var users = scope.ServiceProvider
                .GetRequiredService<UserManager<ApplicationUser>>();

            var roles = scope.ServiceProvider
                .GetRequiredService<RoleManager<IdentityRole>>();


            await RequireAdminAsync(actor, users);


            // Load colleges.

            var colleges = await db.Colleges
                .AsNoTracking()
                .OrderBy(c => c.Name)
                .Select(c => new CollegeOption(
                    c.Id,
                    c.Code,
                    c.Name,
                    c.IsActive))
                .ToListAsync(cancellationToken);


            // Identify eligible approved teachers.

            var teacherRole =
                await roles.FindByNameAsync(TeacherRole);

            var eligibleTeachers =
                new List<TeacherOption>();


            if (teacherRole is not null)
            {
                var roleId = teacherRole.Id;

                eligibleTeachers = await db.TeacherProfiles
                    .AsNoTracking()
                    .Where(t =>

                        t.ApprovalStatus ==
                            TeacherApprovalStatus.Approved &&

                        t.Department.IsActive &&

                        t.Department.College.IsActive &&

                        db.UserRoles.Any(ur =>
                            ur.UserId == t.UserId &&
                            ur.RoleId == roleId) &&

                        !db.DepartmentHeadAssignments.Any(a =>
                            a.UserId == t.UserId &&
                            a.EndedAtUtc == null) &&

                        !db.CollegeSecretaryAssignments.Any(a =>
                            a.UserId == t.UserId &&
                            a.EndedAtUtc == null))

                    .OrderBy(t => t.FullName)

                    .Select(t => new TeacherOption(
                        t.Id,
                        t.Department.CollegeId,
                        t.DepartmentId,
                        t.Department.Name,
                        t.FullName,
                        t.User.Email))

                    .ToListAsync(cancellationToken);
            }


            // Load active and historical designations.

            var assignments = await db.CollegeSecretaryAssignments
                .AsNoTracking()

                .OrderByDescending(a => a.AssignedAtUtc)

                .ThenByDescending(a => a.Id)

                .Select(a => new AssignmentRow(
                    a.Id,
                    a.CollegeId,
                    a.UserId,

                    a.User.TeacherProfile != null
                        ? a.User.TeacherProfile.FullName
                        : (a.User.UserName ?? a.UserId),

                    a.User.Email,

                    a.AssignedByUser.UserName
                        ?? a.AssignedByUserId,

                    a.AssignedAtUtc,

                    a.EndedByUser == null
                        ? null
                        : (a.EndedByUser.UserName
                            ?? a.EndedByUserId),

                    a.EndedAtUtc,

                    a.EndReason))

                .ToListAsync(cancellationToken);


            return new ManagementData(
                colleges,
                eligibleTeachers,
                assignments);
        }


        // ==================================================
        // DESIGNATE COLLEGE SECRETARY
        // ==================================================

        public async Task<int> AssignAsync(
            ClaimsPrincipal actor,
            int collegeId,
            int teacherProfileId,
            CancellationToken cancellationToken = default)
        {
            if (collegeId <= 0 || teacherProfileId <= 0)
            {
                throw new InvalidOperationException(
                    "Select a college and an eligible approved teacher.");
            }


            await using var scope =
                _scopeFactory.CreateAsyncScope();

            var db = scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

            var users = scope.ServiceProvider
                .GetRequiredService<UserManager<ApplicationUser>>();

            var roles = scope.ServiceProvider
                .GetRequiredService<RoleManager<IdentityRole>>();


            // Keep designation and role changes atomic.

            await using var transaction = await db.Database
                .BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);


            var administrator =
                await RequireAdminAsync(actor, users);


            // Verify institutional affiliation.

            var teacher = await db.TeacherProfiles
                .AsNoTracking()

                .Include(t => t.Department)
                    .ThenInclude(d => d.College)

                .SingleOrDefaultAsync(
                    t => t.Id == teacherProfileId &&
                         t.Department.CollegeId == collegeId,
                    cancellationToken);


            if (teacher is null)
            {
                throw new InvalidOperationException(
                    "The teacher does not belong to the selected college.");
            }


            if (teacher.ApprovalStatus !=
                TeacherApprovalStatus.Approved)
            {
                throw new InvalidOperationException(
                    "Only approved teachers may be designated " +
                    "as College Secretaries.");
            }


            if (!teacher.Department.IsActive ||
                !teacher.Department.College.IsActive)
            {
                throw new InvalidOperationException(
                    "The selected college and department must be active.");
            }


            var targetUser =
                await users.FindByIdAsync(teacher.UserId);


            if (targetUser is null ||
                !await users.IsInRoleAsync(
                    targetUser, TeacherRole))
            {
                throw new InvalidOperationException(
                    "The selected user must have an active Teacher role.");
            }


            // ==============================================
            // PREVENT CONFLICTING DESIGNATIONS
            // ==============================================

            // A currently designated Department Head
            // cannot also be designated as College Secretary.

            if (await db.DepartmentHeadAssignments.AnyAsync(
                a => a.UserId == targetUser.Id &&
                     a.EndedAtUtc == null,
                cancellationToken))
            {
                throw new InvalidOperationException(
                    "An active Department Head cannot also be designated " +
                    "as College Secretary. End the head designation first.");
            }


            // Only one active College Secretary per college.

            if (await db.CollegeSecretaryAssignments.AnyAsync(
                a => a.CollegeId == collegeId &&
                     a.EndedAtUtc == null,
                cancellationToken))
            {
                throw new InvalidOperationException(
                    "This college already has a designated secretary. " +
                    "End the current designation before appointing a replacement.");
            }


            // Only one active designation per account.

            if (await db.CollegeSecretaryAssignments.AnyAsync(
                a => a.UserId == targetUser.Id &&
                     a.EndedAtUtc == null,
                cancellationToken))
            {
                throw new InvalidOperationException(
                    "This teacher already has an active " +
                    "College Secretary designation.");
            }


            // ==============================================
            // CREATE IDENTITY ROLE IF NECESSARY
            // ==============================================

            if (!await roles.RoleExistsAsync(
                CollegeSecretaryRole))
            {
                EnsureIdentitySuccess(

                    await roles.CreateAsync(
                        new IdentityRole(
                            CollegeSecretaryRole)),

                    "Unable to create the CollegeSecretary role.");
            }


            // ==============================================
            // CREATE DESIGNATION RECORD
            // ==============================================

            var assignment = new CollegeSecretaryAssignment
            {
                CollegeId = collegeId,

                UserId = targetUser.Id,

                AssignedByUserId = administrator.Id,

                AssignedAtUtc = DateTime.UtcNow
            };


            db.CollegeSecretaryAssignments.Add(assignment);

            await db.SaveChangesAsync(cancellationToken);


            // ==============================================
            // GRANT ADDITIONAL COLLEGE SECRETARY ROLE
            // ==============================================

            // Keep the existing Teacher role.

            if (!await users.IsInRoleAsync(
                targetUser, CollegeSecretaryRole))
            {
                EnsureIdentitySuccess(

                    await users.AddToRoleAsync(
                        targetUser,
                        CollegeSecretaryRole),

                    "Unable to grant College Secretary privileges.");
            }


            // Refresh the user's security stamp.

            EnsureIdentitySuccess(

                await users.UpdateSecurityStampAsync(
                    targetUser),

                "Unable to refresh the designated user's security stamp.");


            await transaction.CommitAsync(
                cancellationToken);


            return assignment.Id;
        }


        // ==================================================
        // END DESIGNATION AND REVOKE SECRETARY PRIVILEGES
        // ==================================================

        public async Task EndAssignmentAsync(
            ClaimsPrincipal actor,
            int assignmentId,
            string reason,
            CancellationToken cancellationToken = default)
        {
            reason = (reason ?? string.Empty).Trim();


            if (assignmentId <= 0)
            {
                throw new InvalidOperationException(
                    "Select an assignment.");
            }


            if (string.IsNullOrWhiteSpace(reason) ||
                reason.Length > 1000)
            {
                throw new InvalidOperationException(
                    "An ending reason of up to 1000 characters is required.");
            }


            await using var scope =
                _scopeFactory.CreateAsyncScope();

            var db = scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

            var users = scope.ServiceProvider
                .GetRequiredService<UserManager<ApplicationUser>>();


            await using var transaction = await db.Database
                .BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);


            var administrator =
                await RequireAdminAsync(actor, users);


            var assignment = await db.CollegeSecretaryAssignments
                .SingleOrDefaultAsync(

                    a => a.Id == assignmentId,

                    cancellationToken);


            if (assignment is null)
            {
                throw new InvalidOperationException(
                    "College Secretary assignment not found.");
            }


            if (assignment.EndedAtUtc is not null)
            {
                throw new InvalidOperationException(
                    "This designation has already ended.");
            }


            var targetUser =
                await users.FindByIdAsync(
                    assignment.UserId);


            if (targetUser is null)
            {
                throw new InvalidOperationException(
                    "The designated user account could not be found.");
            }


            // ==============================================
            // RECORD TERMINATION OF DESIGNATION
            // ==============================================

            // Preserve the original designation record.

            assignment.EndedAtUtc = DateTime.UtcNow;

            assignment.EndedByUserId = administrator.Id;

            assignment.EndReason = reason;


            await db.SaveChangesAsync(
                cancellationToken);


            // ==============================================
            // REMOVE COLLEGE SECRETARY PRIVILEGES
            // ==============================================

            var hasOtherActiveAssignment =
                await db.CollegeSecretaryAssignments.AnyAsync(

                    a => a.UserId == assignment.UserId &&
                         a.EndedAtUtc == null,

                    cancellationToken);


            // The Teacher role and account remain unchanged.

            if (!hasOtherActiveAssignment &&

                await users.IsInRoleAsync(
                    targetUser,
                    CollegeSecretaryRole))
            {
                EnsureIdentitySuccess(

                    await users.RemoveFromRoleAsync(
                        targetUser,
                        CollegeSecretaryRole),

                    "Unable to revoke College Secretary privileges.");
            }


            EnsureIdentitySuccess(

                await users.UpdateSecurityStampAsync(
                    targetUser),

                "Unable to refresh the former secretary's security stamp.");


            await transaction.CommitAsync(
                cancellationToken);
        }


        // ==================================================
        // SERVER-SIDE ADMIN AUTHORIZATION
        // ==================================================

        private static async Task<ApplicationUser>
            RequireAdminAsync(
                ClaimsPrincipal actor,
                UserManager<ApplicationUser> users)
        {
            if (actor?.Identity?.IsAuthenticated != true ||
                !actor.IsInRole(AdminRole))
            {
                throw new UnauthorizedAccessException(
                    "Administrator authorization is required.");
            }


            var userId =
                users.GetUserId(actor);


            if (string.IsNullOrWhiteSpace(userId))
            {
                throw new UnauthorizedAccessException(
                    "Administrator account could not be identified.");
            }


            var user =
                await users.FindByIdAsync(userId);


            // A stale sign-in claim alone is insufficient.
            // Verify the current role in the database.

            if (user is null ||

                !await users.IsInRoleAsync(
                    user, AdminRole))
            {
                throw new UnauthorizedAccessException(
                    "Administrator privileges are no longer active.");
            }


            return user;
        }


        // ==================================================
        // IDENTITY OPERATION VALIDATION
        // ==================================================

        private static void EnsureIdentitySuccess(
            IdentityResult result,
            string message)
        {
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(

                    message + " " +

                    string.Join(
                        " ",
                        result.Errors.Select(
                            e => e.Description)));
            }
        }
    }
}