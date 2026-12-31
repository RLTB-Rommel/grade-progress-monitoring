using System;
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
    public sealed partial class TeacherAssessmentService
    {
        public sealed record FacultyProfileInfo(string InstructorName, string College, string Department, string? FacultyPosition);

        // Authorization is checked from the authenticated account on every read/write.
        // The profile's reporting position never determines access or academic permissions.
        private static async Task<string> RequireFacultyProfileActorAsync(ClaimsPrincipal actor, UserManager<ApplicationUser> users)
        {
            var userId = actor.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (actor.Identity?.IsAuthenticated != true || !actor.IsInRole("Teacher") || string.IsNullOrWhiteSpace(userId))
                throw new UnauthorizedAccessException("An approved teacher account is required.");
            var account = await users.FindByIdAsync(userId);
            if (account is null || !await users.IsInRoleAsync(account, "Teacher") ||
                (users.SupportsUserLockout && await users.IsLockedOutAsync(account)))
                throw new UnauthorizedAccessException("Your teacher account is not active.");
            return userId;
        }

        private static IQueryable<TeacherProfile> ApprovedFacultyProfiles(ApplicationDbContext db, string userId) =>
            db.TeacherProfiles.Where(t => t.UserId == userId &&
                t.ApprovalStatus == TeacherApprovalStatus.Approved && t.Department.IsActive && t.Department.College.IsActive);

        public async Task<FacultyProfileInfo> GetFacultyProfileAsync(ClaimsPrincipal actor, CancellationToken ct = default)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var userId = await RequireFacultyProfileActorAsync(actor, users);
            var profile = await ApprovedFacultyProfiles(db, userId).AsNoTracking()
                .Select(t => new FacultyProfileInfo(t.FullName, t.Department.College.Name, t.Department.Name,
                    EF.Property<string?>(t, "FacultyPosition"))).SingleOrDefaultAsync(ct);
            if (profile is null) throw new UnauthorizedAccessException("An approved teacher profile is required.");
            return profile;
        }

        public async Task<FacultyProfileInfo> SaveFacultyPositionAsync(ClaimsPrincipal actor, string? value,
            string? expectedPosition, CancellationToken ct = default)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var userId = await RequireFacultyProfileActorAsync(actor, users);
            var position = value?.Trim() ?? "";
            if (position.Length == 0 || position.Length > 150 || position.Any(char.IsControl))
                throw new InvalidOperationException("Enter your official faculty position (1–150 characters, on one line).");

            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var teacher = await ApprovedFacultyProfiles(db, userId)
                .Include(t => t.Department).ThenInclude(d => d.College).SingleOrDefaultAsync(ct);
            if (teacher is null) throw new UnauthorizedAccessException("An approved teacher profile is required.");

            // Mapped EF shadow property resides on the existing TeacherProfiles table.
            var field = db.Entry(teacher).Property<string?>("FacultyPosition");
            if (!string.Equals(field.CurrentValue, expectedPosition, StringComparison.Ordinal))
                throw new InvalidOperationException("Your faculty position was updated in another session. Refresh this page before saving.");
            field.CurrentValue = position;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return new FacultyProfileInfo(teacher.FullName, teacher.Department.College.Name, teacher.Department.Name, position);
        }
    }
}
