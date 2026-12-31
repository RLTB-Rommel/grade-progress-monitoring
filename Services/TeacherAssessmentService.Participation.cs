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
        public sealed record ParticipationStudent(int EnrollmentId, string StudentNo, string StudentName);
        public sealed record ParticipationPageData(ClassOffering Offering, int? ActiveRevisionId,
            bool RecitationEnabled, List<ParticipationStudent> Students, List<AttendanceMeeting> ConductedMeetings,
            List<ParticipationOpportunityEvent> History);

        public sealed record ParticipationInput(int EnrollmentId, int MeetingId, ParticipationMethod Method,
            ParticipationOutcome Outcome, string Topic, string? StudentFeedback);

        public async Task<ParticipationPageData> GetParticipationAsync(ClaimsPrincipal actor, int classId,
            CancellationToken ct = default)
        {
            if (actor.Identity?.IsAuthenticated != true)
                throw new UnauthorizedAccessException("Teacher authentication is required.");
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var access = await RequireTeacherAsync(actor, classId, db, users, ct);
            var active = await LoadActiveAsync(db, access, ct);
            bool enabled = active?.Definition.Components.Any(c =>
                c.IsEnabled && c.ComponentType == ComponentType.Recitation) == true;
            var students = await db.Enrollments.AsNoTracking().Where(e => e.ClassOfferingId == classId)
                .OrderBy(e => e.StudentName).ThenBy(e => e.StudentNo)
                .Select(e => new ParticipationStudent(e.EnrollmentId, e.StudentNo, e.StudentName))
                .ToListAsync(ct);
            var meetings = await db.AttendanceMeetings.AsNoTracking()
                .Where(m => m.ClassOfferingId == classId && m.Status == AttendanceMeetingStatus.Conducted && m.ConductedAtUtc != null)
                .OrderByDescending(m => m.MeetingDate).ThenByDescending(m => m.StartTime).ToListAsync(ct);
            var history = await db.ParticipationOpportunityEvents.AsNoTracking()
                .Where(e => e.ClassOfferingId == classId).OrderByDescending(e => e.Id).ToListAsync(ct);
            return new ParticipationPageData(access.Offering, active?.Revision.Id, enabled, students, meetings, history);
        }

        public Task AddParticipationAsync(ClaimsPrincipal actor, int classId, int activeRevisionId,
            ParticipationInput input, CancellationToken ct = default) =>
            WriteParticipationAsync(actor, classId, activeRevisionId, async (db, access) =>
            {
                ArgumentNullException.ThrowIfNull(input);
                if (input.Outcome == ParticipationOutcome.Voided)
                    throw new InvalidOperationException("Record an actual opportunity first.");
                var snapshot = await BuildParticipationSnapshotAsync(db, access, input,
                    Guid.NewGuid().ToString("N"), 1, null, ct);
                db.ParticipationOpportunityEvents.Add(snapshot);
                db.AuthorizeParticipationEvent(snapshot);
            }, ct);

        // Corrections are append-only and scoped to the latest saved revision.
        // Changing a student's identity or meeting requires void + new offer.
        public Task ReviseParticipationAsync(ClaimsPrincipal actor, int classId, int activeRevisionId,
            int expectedEventId, ParticipationInput input, string reason, CancellationToken ct = default) =>
            WriteParticipationAsync(actor, classId, activeRevisionId, async (db, access) =>
            {
                ArgumentNullException.ThrowIfNull(input);
                var previous = await db.ParticipationOpportunityEvents.AsNoTracking()
                    .SingleOrDefaultAsync(e => e.Id == expectedEventId && e.ClassOfferingId == classId, ct)
                    ?? throw new UnauthorizedAccessException("The participation record is unavailable.");
                if (await db.ParticipationOpportunityEvents.AnyAsync(e =>
                    e.OpportunityKey == previous.OpportunityKey && e.Revision > previous.Revision, ct))
                    throw new InvalidOperationException("The opportunity has changed. Refresh the page.");
                if (previous.Outcome == ParticipationOutcome.Voided)
                    throw new InvalidOperationException("A voided opportunity cannot be edited. Record a new opportunity if needed.");
                if (input.EnrollmentId != previous.EnrollmentId || input.MeetingId != previous.AttendanceMeetingId)
                    throw new InvalidOperationException("To correct the student or meeting, void this record and create a new one.");

                reason = (reason ?? "").Trim();
                if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
                    throw new InvalidOperationException("Provide a revision reason of 1–500 characters.");
                // Voiding retains the former content in its final snapshot.
                if (input.Outcome == ParticipationOutcome.Voided)
                    input = new ParticipationInput(previous.EnrollmentId, previous.AttendanceMeetingId,
                        previous.Method, ParticipationOutcome.Voided, previous.Topic, previous.StudentFeedback);

                var snapshot = await BuildParticipationSnapshotAsync(db, access, input,
                    previous.OpportunityKey, checked(previous.Revision + 1), reason, ct);
                if (snapshot.Method == previous.Method && snapshot.Outcome == previous.Outcome &&
                    snapshot.Topic == previous.Topic && snapshot.StudentFeedback == previous.StudentFeedback)
                    throw new InvalidOperationException("No participation changes were entered.");
                if (snapshot.RecordedAtUtc <= previous.RecordedAtUtc)
                    throw new InvalidOperationException("The correction time must follow the previous record. Refresh and try again.");

                db.ParticipationOpportunityEvents.Add(snapshot);
                db.AuthorizeParticipationEvent(snapshot);
            }, ct);

        private static async Task<ParticipationOpportunityEvent> BuildParticipationSnapshotAsync(
            ApplicationDbContext db, TeacherAccess access, ParticipationInput input,
            string key, int version, string? reason, CancellationToken ct)
        {
            int classId = access.Offering.ClassOfferingId;
            if (!await db.Enrollments.AnyAsync(e => e.EnrollmentId == input.EnrollmentId &&
                e.ClassOfferingId == classId, ct))
                throw new UnauthorizedAccessException("Select a student in your class roster.");
            var meeting = await db.AttendanceMeetings.AsNoTracking().SingleOrDefaultAsync(m =>
                m.Id == input.MeetingId && m.ClassOfferingId == classId &&
                m.Status == AttendanceMeetingStatus.Conducted, ct);
            if (meeting is null || !meeting.ConductedAtUtc.HasValue)
                throw new InvalidOperationException("Select a conducted class meeting. Scheduled or cancelled meetings are not eligible.");
            var feedback = input.StudentFeedback?.Trim();
            var snapshot = new ParticipationOpportunityEvent
            {
                OpportunityKey = key,
                Revision = version,
                ClassOfferingId = classId,
                EnrollmentId = input.EnrollmentId,
                AttendanceMeetingId = meeting.Id,
                Method = input.Method,
                Outcome = input.Outcome,
                Topic = (input.Topic ?? "").Trim(),
                StudentFeedback = string.IsNullOrWhiteSpace(feedback) ? null : feedback,
                ChangeReason = reason,
                RecordedByUserId = access.UserId,
                RecordedAtUtc = DateTime.UtcNow
            };
            ParticipationMonitoringRules.ValidateSnapshot(snapshot);
            return snapshot;
        }

        private async Task WriteParticipationAsync(ClaimsPrincipal actor, int classId, int expectedRevisionId,
            Func<ApplicationDbContext, TeacherAccess, Task> action, CancellationToken ct)
        {
            if (actor.Identity?.IsAuthenticated != true)
                throw new UnauthorizedAccessException("Teacher authentication is required.");
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var access = await RequireTeacherAsync(actor, classId, db, users, ct);
            var active = await LoadActiveAsync(db, access, ct);
            if (active is null || active.Revision.Id != expectedRevisionId ||
                !active.Definition.Components.Any(c => c.IsEnabled && c.ComponentType == ComponentType.Recitation))
                throw new InvalidOperationException("Activate an approved configuration with Recitation enabled, then refresh.");

            await action(db, access);
            try
            {
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }
            catch (DbUpdateException ex)
            {
                throw new InvalidOperationException("The participation record could not be saved or was changed elsewhere. Refresh and try again.", ex);
            }
        }
    }
}
