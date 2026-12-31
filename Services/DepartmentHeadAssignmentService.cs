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
    public sealed class DepartmentHeadAssignmentService
    {
        public const string DepartmentHeadRole = "DepartmentHead";

        private const string AdminRole = "Admin";

        private const string TeacherRole = "Teacher";

        private readonly IServiceScopeFactory _scopeFactory;


        public DepartmentHeadAssignmentService(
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

        public sealed record DepartmentOption(
            int Id,
            int CollegeId,
            string Code,
            string Name,
            bool IsActive);

        public sealed record TeacherOption(
            int Id,
            int DepartmentId,
            string FullName,
            string? Email);

        public sealed record AssignmentRow(
            int Id,
            int CollegeId,
            int DepartmentId,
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
            IReadOnlyList<DepartmentOption> Departments,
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


            // Load departments.

            var departments = await db.Departments
                .AsNoTracking()
                .OrderBy(d => d.Name)
                .Select(d => new DepartmentOption(
                    d.Id,
                    d.CollegeId,
                    d.Code,
                    d.Name,
                    d.IsActive))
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

                        // Exclude active College Secretaries.

                        !db.CollegeSecretaryAssignments.Any(a =>
                            a.UserId == t.UserId &&
                            a.EndedAtUtc == null))

                    .OrderBy(t => t.FullName)

                    .Select(t => new TeacherOption(
                        t.Id,
                        t.DepartmentId,
                        t.FullName,
                        t.User.Email))

                    .ToListAsync(cancellationToken);
            }


            // Load both active and historical designations.

            var assignments = await db.DepartmentHeadAssignments
                .AsNoTracking()

                .OrderByDescending(a => a.AssignedAtUtc)

                .ThenByDescending(a => a.Id)

                .Select(a => new AssignmentRow(
                    a.Id,
                    a.Department.CollegeId,
                    a.DepartmentId,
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
                departments,
                eligibleTeachers,
                assignments);
        }


        // ==================================================
        // DESIGNATE DEPARTMENT HEAD
        // ==================================================

        public async Task<int> AssignAsync(
            ClaimsPrincipal actor,
            int departmentId,
            int teacherProfileId,
            CancellationToken cancellationToken = default)
        {
            if (departmentId <= 0 || teacherProfileId <= 0)
            {
                throw new InvalidOperationException(
                    "Select a department and an approved teacher.");
            }


            await using var scope =
                _scopeFactory.CreateAsyncScope();

            var db = scope.ServiceProvider
                .GetRequiredService<ApplicationDbContext>();

            var users = scope.ServiceProvider
                .GetRequiredService<UserManager<ApplicationUser>>();

            var roles = scope.ServiceProvider
                .GetRequiredService<RoleManager<IdentityRole>>();


            await using var transaction = await db.Database
                .BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);


            var administrator =
                await RequireAdminAsync(actor, users);


            // Verify teacher's institutional affiliation.

            var teacher = await db.TeacherProfiles
                .AsNoTracking()

                .Include(t => t.Department)
                    .ThenInclude(d => d.College)

                .SingleOrDefaultAsync(
                    t => t.Id == teacherProfileId &&
                         t.DepartmentId == departmentId,

                    cancellationToken);


            if (teacher is null)
            {
                throw new InvalidOperationException(
                    "The teacher does not belong " +
                    "to the selected department.");
            }


            if (teacher.ApprovalStatus !=
                TeacherApprovalStatus.Approved)
            {
                throw new InvalidOperationException(
                    "Only approved teachers may be designated " +
                    "as department heads.");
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
                    targetUser,
                    TeacherRole))
            {
                throw new InvalidOperationException(
                    "The selected user must have an active Teacher role.");
            }


            // ==============================================
            // PREVENT CONFLICTING DESIGNATIONS
            // ==============================================

            // The College Secretary must be independent
            // of the Department Heads whose requests
            // they will review.

            if (await db.CollegeSecretaryAssignments.AnyAsync(

                a => a.UserId == targetUser.Id &&

                     a.EndedAtUtc == null,

                cancellationToken))
            {
                throw new InvalidOperationException(

                    "An active College Secretary cannot also be designated " +

                    "as Department Head. End the secretary designation first.");
            }


            // ==============================================
            // PREVENT DUPLICATE DEPARTMENT HEADS
            // ==============================================

            // Only one active Department Head per department.

            if (await db.DepartmentHeadAssignments.AnyAsync(

                a => a.DepartmentId == departmentId &&

                     a.EndedAtUtc == null,

                cancellationToken))
            {
                throw new InvalidOperationException(

                    "This department already has a designated head. " +

                    "End the current assignment before appointing a replacement.");
            }


            // Only one active head designation per teacher.

            if (await db.DepartmentHeadAssignments.AnyAsync(

                a => a.UserId == teacher.UserId &&

                     a.EndedAtUtc == null,

                cancellationToken))
            {
                throw new InvalidOperationException(

                    "This teacher already has an active head designation. " +

                    "End that assignment before creating a new one.");
            }


            // ==============================================
            // CREATE IDENTITY ROLE IF NECESSARY
            // ==============================================

            if (!await roles.RoleExistsAsync(
                DepartmentHeadRole))
            {
                EnsureIdentitySuccess(

                    await roles.CreateAsync(
                        new IdentityRole(DepartmentHeadRole)),

                    "Unable to create the DepartmentHead role.");
            }


            // ==============================================
            // CREATE DESIGNATION RECORD
            // ==============================================

            var assignment = new DepartmentHeadAssignment
            {
                DepartmentId = departmentId,

                UserId = targetUser.Id,

                AssignedByUserId = administrator.Id,

                AssignedAtUtc = DateTime.UtcNow
            };


            db.DepartmentHeadAssignments.Add(assignment);


            await db.SaveChangesAsync(
                cancellationToken);


            // ==============================================
            // GRANT DEPARTMENT HEAD ROLE
            // ==============================================

            // Retain the existing Teacher role.

            if (!await users.IsInRoleAsync(
                targetUser,
                DepartmentHeadRole))
            {
                EnsureIdentitySuccess(

                    await users.AddToRoleAsync(
                        targetUser,
                        DepartmentHeadRole),

                    "Unable to grant Department Head privileges.");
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
        // END DESIGNATION AND REVOKE HEAD PRIVILEGES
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


            var assignment = await db.DepartmentHeadAssignments

                .SingleOrDefaultAsync(

                    a => a.Id == assignmentId,

                    cancellationToken);


            if (assignment is null)
            {
                throw new InvalidOperationException(
                    "Department Head assignment not found.");
            }


            if (assignment.EndedAtUtc.HasValue)
            {
                throw new InvalidOperationException(
                    "This assignment has already ended.");
            }


            var targetUser = await users.FindByIdAsync(
                assignment.UserId);


            if (targetUser is null)
            {
                throw new InvalidOperationException(
                    "The designated user account could not be found.");
            }


            // ==============================================
            // RECORD TERMINATION OF DESIGNATION
            // ==============================================

            // Do not delete the original assignment.

            assignment.EndedAtUtc = DateTime.UtcNow;

            assignment.EndedByUserId = administrator.Id;

            assignment.EndReason = reason;


            await db.SaveChangesAsync(
                cancellationToken);


            // ==============================================
            // REMOVE DEPARTMENT HEAD PRIVILEGES
            // ==============================================

            bool hasOtherActiveAssignment =

                await db.DepartmentHeadAssignments.AnyAsync(

                    a => a.UserId == assignment.UserId &&

                         a.EndedAtUtc == null,

                    cancellationToken);


            // Retain the Teacher role and original account.

            if (!hasOtherActiveAssignment &&

                await users.IsInRoleAsync(
                    targetUser,
                    DepartmentHeadRole))
            {
                EnsureIdentitySuccess(

                    await users.RemoveFromRoleAsync(
                        targetUser,
                        DepartmentHeadRole),

                    "Unable to revoke Department Head privileges.");
            }


            EnsureIdentitySuccess(

                await users.UpdateSecurityStampAsync(
                    targetUser),

                "Unable to refresh the former head's security stamp.");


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


            // Verify the current role in the database.
            // A stale sign-in claim alone is not sufficient.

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