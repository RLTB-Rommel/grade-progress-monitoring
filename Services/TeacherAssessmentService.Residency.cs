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
    public sealed partial class TeacherAssessmentService
    {
        public sealed record ResidencyAdminData(string StudentUserId, string StudentNumber, string StudentName,
            IReadOnlyList<StudentResidencySnapshot> History);
        public sealed record ResidencyAdminInput(string StudentNumber, string Program, int MaximumYears,
            DateOnly FirstAdmissionDate, DateOnly LastEligibleDate, DateOnly VerifiedOn,
            string RegistrarReference, bool OfficialRecordConfirmed, string? ChangeReason, bool Withdraw);

        public async Task<ResidencyAdminData> FindResidencyStudentAsync(ClaimsPrincipal actor,
            string studentNumber, CancellationToken ct = default)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await RequireResidencyAdministratorAsync(actor, users);
            var identity = await ResolveResidencyStudentAsync(db, users, studentNumber, ct);
            var history = await db.StudentResidencySnapshots.AsNoTracking()
                .Where(r => r.StudentUserId == identity.UserId && r.StudentNumber == identity.Number)
                .OrderByDescending(r => r.Revision).ToListAsync(ct);
            return new(identity.UserId, identity.Number, identity.Name, history);
        }

        public async Task SaveResidencyReviewAsync(ClaimsPrincipal actor, ResidencyAdminInput input,
            string expectedStudentUserId, int? expectedLatestId, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(input);
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var actorId = await RequireResidencyAdministratorAsync(actor, users);
            var identity = await ResolveResidencyStudentAsync(db, users, input.StudentNumber, ct);
            if (!string.Equals(identity.UserId, expectedStudentUserId, StringComparison.Ordinal))
                throw new InvalidOperationException("The linked student account changed. Find and verify the student again.");
            var previous = await db.StudentResidencySnapshots.AsNoTracking()
                .Where(r => r.StudentUserId == identity.UserId && r.StudentNumber == identity.Number)
                .OrderByDescending(r => r.Revision).FirstOrDefaultAsync(ct);
            if (previous?.Id != expectedLatestId)
                throw new InvalidOperationException("This residency record changed. Search for the student again.");
            if (input.Withdraw && (previous is null || previous.Withdrawn))
                throw new InvalidOperationException("There is no active verification to withdraw.");
            if (!input.Withdraw && !input.OfficialRecordConfirmed)
                throw new InvalidOperationException("Confirm the actual registrar-verified record before saving.");

            var reason = (input.ChangeReason ?? "").Trim();
            if (previous is not null && (reason.Length == 0 || reason.Length > 500))
                throw new InvalidOperationException("A reason is required for every revision or withdrawal.");
            // Withdrawal preserves the old values for audit but suppresses the
            // entire record from teacher alerts until another verification.
            var row = new StudentResidencySnapshot
            {
                StudentUserId = identity.UserId,
                StudentNumber = identity.Number,
                Revision = checked((previous?.Revision ?? 0) + 1),
                Program = input.Withdraw ? previous!.Program : (input.Program ?? "").Trim(),
                MaximumYears = input.Withdraw ? previous!.MaximumYears : input.MaximumYears,
                FirstAdmissionDate = input.Withdraw ? previous!.FirstAdmissionDate : input.FirstAdmissionDate,
                LastEligibleDate = input.Withdraw ? previous!.LastEligibleDate : input.LastEligibleDate,
                VerifiedOn = input.Withdraw ? previous!.VerifiedOn : input.VerifiedOn,
                RegistrarReference = input.Withdraw ? previous!.RegistrarReference : (input.RegistrarReference ?? "").Trim(),
                ChangeReason = previous is null ? null : reason,
                Withdrawn = input.Withdraw,
                RecordedByUserId = actorId,
                RecordedAtUtc = DateTime.UtcNow
            };
            if (previous is not null && row.RecordedAtUtc <= previous.RecordedAtUtc)
                throw new InvalidOperationException("The revision time must follow the previous record.");
            AcademicRiskRules.ValidateSnapshot(row, AcademicRiskRules.PhilippineDate(DateTimeOffset.UtcNow));
            db.StudentResidencySnapshots.Add(row);
            db.AuthorizeResidencySnapshot(row);
            try
            {
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }
            catch (DbUpdateException ex)
            {
                throw new InvalidOperationException("Could not save the residency record. Search for the student again.", ex);
            }
        }

        private sealed record ResidencyIdentity(string UserId, string Number, string Name);

        private static async Task<string> RequireResidencyAdministratorAsync(ClaimsPrincipal actor,
            UserManager<ApplicationUser> users)
        {
            if (actor.Identity?.IsAuthenticated != true || !actor.IsInRole("Admin"))
                throw new UnauthorizedAccessException("Administrator authorization is required.");
            var actorId = users.GetUserId(actor);
            if (string.IsNullOrWhiteSpace(actorId))
                throw new UnauthorizedAccessException("Administrator account is unavailable.");
            var user = await users.FindByIdAsync(actorId);
            if (user is null || !await users.IsInRoleAsync(user, "Admin") ||
                (users.SupportsUserLockout && await users.IsLockedOutAsync(user)))
                throw new UnauthorizedAccessException("Administrator privileges are no longer active.");
            return actorId;
        }

        private static async Task<ResidencyIdentity> ResolveResidencyStudentAsync(ApplicationDbContext db,
            UserManager<ApplicationUser> users, string studentNumber, CancellationToken ct)
        {
            string number = AcademicRiskRules.NormalizeStudentNumber(studentNumber);
            if (number.Length is 0 or > 100)
                throw new InvalidOperationException("Enter the student's exact institutional student number.");

            var matches = await db.Enrollments.AsNoTracking()
                .Where(e => e.StudentNo.Trim().ToUpper() == number && e.StudentUserId != null)
                .Select(e => new { e.StudentUserId, e.StudentName }).ToListAsync(ct);
            var ids = matches.Select(e => e.StudentUserId).Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct().ToList();
            if (ids.Count != 1)
                throw new InvalidOperationException(ids.Count == 0
                    ? "No uniquely linked student account was found. Ask the student to claim the enrollment first."
                    : "Conflicting linked student accounts. Resolve the identity with the registrar before recording residency.");
            var user = await users.FindByIdAsync(ids[0]!);
            if (user is null || !await users.IsInRoleAsync(user, "Student"))
                throw new InvalidOperationException("The linked student account requires review.");
            // A single account associated with different institutional numbers
            // must be resolved rather than merging any residency histories.
            bool conflicting = await db.Enrollments.AsNoTracking().AnyAsync(e =>
                e.StudentUserId == ids[0] && e.StudentNo.Trim().ToUpper() != number, ct);
            if (conflicting)
                throw new InvalidOperationException("The student account is linked to different student numbers. Resolve the identity first.");

            return new(ids[0]!, number, string.Join(" / ", matches.Select(e => e.StudentName)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s)));
        }
    }
}
