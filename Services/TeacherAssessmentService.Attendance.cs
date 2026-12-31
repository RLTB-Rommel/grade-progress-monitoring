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
    // Shared by the teacher and student pages. Only conducted meetings contribute
    // attendance records; scheduled and conducted meetings form the registered
    // schedule denominator, with cancelled meetings excluded.
    public static class AttendanceMonitoringRules
    {
        public sealed record Summary(
            int Present, int Late, int Absent, int Excused, int Unrecorded,
            decimal AbsenceUnits, decimal ScheduledUnits, decimal? ThresholdValue,
            int ConsecutiveAbsences, int LongestConsecutiveAbsences, decimal LateConvertedAbsenceUnits,
            bool Warning, bool DropReview)
        {
            public string Alert => DropReview ? "For drop review" :
                Warning ? "Warning" : Present + Late + Absent + Excused == 0 ? "No records yet" : "Below threshold";
        }

        public static Summary Compute(AttendancePolicy policy,
            IEnumerable<AttendanceMeeting> meetings,
            IEnumerable<AttendanceRecord> studentRecords)
        {
            var schedule = meetings.Where(m => m.Status != AttendanceMeetingStatus.Cancelled)
                .OrderBy(m => m.MeetingDate).ThenBy(m => m.StartTime).ThenBy(m => m.Id).ToList();
            var records = studentRecords.ToDictionary(r => r.AttendanceMeetingId);
            decimal Units(AttendanceMeeting meeting) =>
                policy.CountingBasis == AttendanceCountingBasis.ContactHours
                    ? meeting.ContactMinutes / 60m : 1m;

            var scheduledUnits = schedule.Sum(Units);
            int present = 0, late = 0, absent = 0, excused = 0, unrecorded = 0;
            decimal absenceUnits = 0m;
            int streak = 0, longest = 0;
            foreach (var meeting in schedule.Where(m => m.Status == AttendanceMeetingStatus.Conducted))
            {
                var status = records.TryGetValue(meeting.Id, out var r)
                    ? r.Status : AttendanceStatus.NotRecorded;
                // Only actual counted absences form a streak. Late arrivals
                // remain a separately accumulated conversion. Unknown records
                // cannot establish consecutive absences and break the verified run.
                bool countedAbsence = status == AttendanceStatus.Absent ||
                    (status == AttendanceStatus.ExcusedAbsence &&
                     policy.ExcusedAbsences == ExcusedAbsenceTreatment.CountAsAbsence);
                streak = countedAbsence ? streak + 1 : 0;
                longest = Math.Max(longest, streak);

                switch (status)
                {
                    case AttendanceStatus.Present: present++; break;
                    case AttendanceStatus.Late: late++; break;
                    case AttendanceStatus.Absent:
                        absent++; absenceUnits += Units(meeting); break;
                    case AttendanceStatus.ExcusedAbsence:
                        excused++;
                        if (policy.ExcusedAbsences == ExcusedAbsenceTreatment.CountAsAbsence)
                            absenceUnits += Units(meeting);
                        break;
                    default: unrecorded++; break;
                }
            }
            decimal lateConverted = 0m;
            if (policy.LateArrivalsPerAbsence is int group && group > 0 &&
                policy.AbsenceUnitsPerLateGroup is decimal converted)
                lateConverted = (late / group) * converted;
            absenceUnits += lateConverted;

            // For percentage-based thresholds the registered schedule must be
            // complete for a full-term interpretation; no schedule is invented.
            bool consecutive = policy.CountingMethod == AttendanceCountingMethod.Consecutive;
            decimal? value = consecutive ? streak :
                policy.ThresholdUnit == AttendanceThresholdUnit.PercentageOfScheduled
                ? scheduledUnits > 0m ? absenceUnits * 100m / scheduledUnits : null
                : absenceUnits;

            // If a confirmed run reached the drop-review limit, retain that flag
            // even when the student later attends. Corrections recompute the run.
            decimal? dropValue = consecutive ? longest : value;
            bool warning = (value.HasValue && value.Value >= policy.AbsenceWarningThreshold) ||
                (policy.LateWarningThreshold is int lw && late >= lw);
            bool drop = (dropValue.HasValue && (policy.DropReviewWhenExceeded
                    ? dropValue.Value > policy.AbsenceDropReviewThreshold
                    : dropValue.Value >= policy.AbsenceDropReviewThreshold)) ||
                (policy.LateDropReviewThreshold is int ld &&
                    (policy.DropReviewWhenExceeded ? late > ld : late >= ld));

            return new Summary(present, late, absent, excused, unrecorded,
                absenceUnits, scheduledUnits, value, streak, longest, lateConverted, warning, drop);
        }

        public static string UnitLabel(AttendancePolicy policy) =>
            policy.CountingBasis == AttendanceCountingBasis.ContactHours ? "hours" : "meetings";

        public static string MethodLabel(AttendancePolicy policy) =>
            policy.CountingMethod == AttendanceCountingMethod.Consecutive
                ? "Consecutive absences" : "Accumulated absences";

        public static string ThresholdText(AttendancePolicy policy, decimal? value) =>
            value is null ? "—" : value.Value.ToString("0.##") +
                (policy.ThresholdUnit == AttendanceThresholdUnit.PercentageOfScheduled
                    ? "%" : " " + UnitLabel(policy));

        public static string StatusLabel(AttendanceStatus status) => status switch
        {
            AttendanceStatus.ExcusedAbsence => "Excused absence",
            AttendanceStatus.NotRecorded => "Not recorded",
            _ => status.ToString()
        };
    }

    public sealed partial class TeacherAssessmentService
    {
        public sealed record AttendanceStudent(int EnrollmentId, string StudentNo, string StudentName);

        public sealed record AttendancePageData(ClassOffering Offering, AttendancePolicy? Policy,
            List<AttendanceMeeting> Meetings, List<AttendanceStudent> Students,
            List<AttendanceRecord> Records, List<AttendanceCorrectionHistory> History,
            List<FacultyMeetingInfo> FacultyReports, List<IfarActivityChoice> IfarActivities);

        public sealed record AttendanceCellInput(int EnrollmentId, AttendanceStatus Status,
            string? Remarks, int? ExpectedRecordId, DateTime? ExpectedUpdatedAtUtc);

        private static Task<AttendancePolicy?> ReadAttendancePolicyAsync(
            ApplicationDbContext db, int classId, CancellationToken ct) =>
            db.ClassAttendancePolicies.AsNoTracking()
                .Where(a => a.ClassOfferingId == classId && a.AttendancePolicy.PublishedAtUtc != null)
                .Select(a => a.AttendancePolicy).SingleOrDefaultAsync(ct);

        public async Task<AttendancePageData> GetAttendanceAsync(ClaimsPrincipal actor,
            int classId, CancellationToken ct = default)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            if (actor.Identity?.IsAuthenticated != true)
                throw new UnauthorizedAccessException("Sign in as an approved teacher.");
            var access = await RequireTeacherAsync(actor, classId, db, users, ct);
            var policy = await ReadAttendancePolicyAsync(db, classId, ct);
            var meetings = await db.AttendanceMeetings.AsNoTracking()
                .Where(m => m.ClassOfferingId == classId)
                .OrderBy(m => m.MeetingDate).ThenBy(m => m.StartTime).ThenBy(m => m.Id)
                .ToListAsync(ct);
            var students = await db.Enrollments.AsNoTracking()
                .Where(e => e.ClassOfferingId == classId)
                .OrderBy(e => e.StudentName).ThenBy(e => e.StudentNo)
                .Select(e => new AttendanceStudent(e.EnrollmentId, e.StudentNo, e.StudentName))
                .ToListAsync(ct);
            var records = await db.AttendanceRecords.AsNoTracking()
                .Where(r => r.ClassOfferingId == classId).ToListAsync(ct);
            var history = await db.AttendanceCorrectionHistories.AsNoTracking()
                .Where(h => h.AttendanceRecord.ClassOfferingId == classId)
                .OrderByDescending(h => h.ChangedAtUtc).ToListAsync(ct);
            return new AttendancePageData(access.Offering, policy, meetings, students, records, history,
                await ReadFacultyMeetingInfosAsync(db, classId, ct), await ReadIfarActivityChoicesAsync(db, classId, ct));
        }

        // A teacher may register a single meeting or a weekly series. A cancelled
        // meeting can be replaced, but it is never deleted or overwritten.
        public Task CreateAttendanceMeetingsAsync(ClaimsPrincipal actor, int classId,
            DateOnly date, TimeOnly start, TimeOnly end, int repeatWeeks, int? replacesId,
            string? remarks, CancellationToken ct = default)
        {
            return WriteAttendanceAsync(actor, classId, async (db, access) =>
            {
                if (date == default || start >= end ||
                    start.Ticks % TimeSpan.TicksPerMinute != 0 ||
                    end.Ticks % TimeSpan.TicksPerMinute != 0)
                    throw new InvalidOperationException("Enter a valid date and start/end times (whole minutes).");
                if (repeatWeeks < 1 || repeatWeeks > 18)
                    throw new InvalidOperationException("Enter 1 to 18 weekly meetings.");
                if (replacesId.HasValue)
                {
                    if (repeatWeeks != 1 || !await db.AttendanceMeetings.AnyAsync(m =>
                        m.Id == replacesId.Value && m.ClassOfferingId == classId &&
                        m.Status == AttendanceMeetingStatus.Cancelled, ct))
                        throw new InvalidOperationException("A replacement must be one meeting linked to a cancelled meeting in this class.");
                    if (await db.AttendanceMeetings.AnyAsync(m => m.ClassOfferingId == classId &&
                        m.ReplacesMeetingId == replacesId.Value &&
                        m.Status != AttendanceMeetingStatus.Cancelled, ct))
                        throw new InvalidOperationException("This cancelled meeting already has an active replacement.");
                }

                remarks = CleanAttendanceText(remarks, 1000);
                var existing = await db.AttendanceMeetings.AsNoTracking()
                    .Where(m => m.ClassOfferingId == classId &&
                        m.Status != AttendanceMeetingStatus.Cancelled).ToListAsync(ct);
                var newDates = Enumerable.Range(0, repeatWeeks).Select(i => date.AddDays(i * 7)).ToList();
                foreach (var d in newDates)
                {
                    if (existing.Any(m => m.MeetingDate == d && m.StartTime < end && start < m.EndTime))
                        throw new InvalidOperationException($"A meeting already overlaps {d:yyyy-MM-dd}. No meetings were added.");
                }
                foreach (var d in newDates)
                    db.AttendanceMeetings.Add(new AttendanceMeeting
                    {
                        ClassOfferingId = classId,
                        MeetingDate = d,
                        StartTime = start,
                        EndTime = end,
                        Status = AttendanceMeetingStatus.Scheduled,
                        Remarks = remarks,
                        ReplacesMeetingId = replacesId,
                        CreatedByUserId = access.UserId,
                        CreatedAtUtc = DateTime.UtcNow
                    });
            }, ct);
        }

        public Task SetAttendanceMeetingStatusAsync(ClaimsPrincipal actor, int classId,
            int meetingId, DateTime? expectedUpdatedAtUtc, AttendanceMeetingStatus status,
            string? reason, CancellationToken ct = default, FacultyMeetingMode? meetingMode = null,
            string? accomplishment = null)
        {
            return WriteAttendanceAsync(actor, classId, async (db, access) =>
            {
                if (status != AttendanceMeetingStatus.Conducted && status != AttendanceMeetingStatus.Cancelled)
                    throw new InvalidOperationException("Select conducted or cancelled.");
                var meeting = await db.AttendanceMeetings.SingleOrDefaultAsync(m =>
                    m.Id == meetingId && m.ClassOfferingId == classId, ct);
                if (meeting is null)
                    throw new UnauthorizedAccessException("Meeting unavailable.");
                if (meeting.Status != AttendanceMeetingStatus.Scheduled ||
                    meeting.UpdatedAtUtc != expectedUpdatedAtUtc)
                    throw new InvalidOperationException("Only a still-scheduled meeting can be finalized. Refresh first.");

                var now = DateTime.UtcNow;
                if (now <= (meeting.UpdatedAtUtc ?? meeting.CreatedAtUtc))
                    throw new InvalidOperationException("The modification time must follow the creation time. Try again.");
                var phNow = now.AddHours(8);
                if (status == AttendanceMeetingStatus.Conducted &&
                    meeting.MeetingDate.ToDateTime(meeting.StartTime) > phNow)
                    throw new InvalidOperationException("Mark a meeting conducted only once its scheduled start time has arrived (Philippine time).");
                if (await db.AttendanceRecords.AnyAsync(r => r.ClassOfferingId == classId &&
                    r.AttendanceMeetingId == meetingId, ct))
                    throw new InvalidOperationException("This meeting already contains attendance records. Administrative review is required.");

                reason = CleanAttendanceText(reason, 1000);
                if (status == AttendanceMeetingStatus.Cancelled && reason is null)
                    throw new InvalidOperationException("Enter the cancellation reason, e.g., class suspension or holiday.");
                meeting.Status = status;
                meeting.UpdatedByUserId = access.UserId;
                meeting.UpdatedAtUtc = now;
                if (status == AttendanceMeetingStatus.Conducted)
                {
                    meeting.ConductedByUserId = access.UserId;
                    meeting.ConductedAtUtc = now;
                    if (meetingMode.HasValue)
                        db.FacultyMeetingReports.Add(NewFacultyMeetingReport(meeting, access.UserId, 1, meetingMode.Value, accomplishment, now));
                }
                else
                {
                    meeting.CancelledByUserId = access.UserId;
                    meeting.CancelledAtUtc = now;
                    meeting.CancellationReason = reason;
                }
            }, ct);
        }

        public Task SaveAttendanceAsync(ClaimsPrincipal actor, int classId, int meetingId,
            IReadOnlyList<AttendanceCellInput> inputs, string? correctionReason,
            CancellationToken ct = default)
        {
            return WriteAttendanceAsync(actor, classId, async (db, access) =>
            {
                if (!await db.AttendanceMeetings.AnyAsync(m => m.Id == meetingId &&
                    m.ClassOfferingId == classId && m.Status == AttendanceMeetingStatus.Conducted, ct))
                    throw new InvalidOperationException("Attendance can only be recorded for conducted meetings.");
                if (inputs.Select(x => x.EnrollmentId).Distinct().Count() != inputs.Count)
                    throw new InvalidOperationException("Duplicate student entries.");
                var enrollmentIds = (await db.Enrollments.AsNoTracking()
                    .Where(e => e.ClassOfferingId == classId).Select(e => e.EnrollmentId)
                    .ToListAsync(ct)).ToHashSet();
                var existing = await db.AttendanceRecords
                    .Where(r => r.ClassOfferingId == classId && r.AttendanceMeetingId == meetingId)
                    .ToDictionaryAsync(r => r.EnrollmentId, ct);
                correctionReason = CleanAttendanceText(correctionReason, 2000);
                foreach (var input in inputs)
                {
                    if (!enrollmentIds.Contains(input.EnrollmentId) || !Enum.IsDefined(input.Status))
                        throw new InvalidOperationException("Invalid student or attendance status.");
                    var remarks = CleanAttendanceText(input.Remarks, 1000);
                    existing.TryGetValue(input.EnrollmentId, out var record);
                    if (record?.Id != input.ExpectedRecordId || record?.UpdatedAtUtc != input.ExpectedUpdatedAtUtc)
                        throw new InvalidOperationException("Attendance has changed since loading. Refresh and try again.");
                    var now = DateTime.UtcNow;
                    if (record is null)
                    {
                        if (input.Status == AttendanceStatus.NotRecorded)
                        {
                            if (remarks is not null)
                                throw new InvalidOperationException("Select an attendance status before saving remarks.");
                            continue;
                        }
                        db.AttendanceRecords.Add(new AttendanceRecord
                        {
                            ClassOfferingId = classId,
                            AttendanceMeetingId = meetingId,
                            EnrollmentId = input.EnrollmentId,
                            Status = input.Status,
                            Remarks = remarks,
                            RecordedByUserId = access.UserId,
                            RecordedAtUtc = now
                        });
                        continue;
                    }
                    if (record.Status == input.Status &&
                        string.Equals(record.Remarks?.Trim() ?? "", remarks ?? "", StringComparison.Ordinal))
                        continue;
                    if (correctionReason is null)
                        throw new InvalidOperationException("Enter a brief reason for changes to previously saved attendance.");
                    if (now <= (record.UpdatedAtUtc ?? record.RecordedAtUtc))
                        throw new InvalidOperationException("The correction time must follow the recording time. Try again.");

                    db.AttendanceCorrectionHistories.Add(new AttendanceCorrectionHistory
                    {
                        AttendanceRecordId = record.Id,
                        PreviousStatus = record.Status,
                        NewStatus = input.Status,
                        PreviousRemarks = record.Remarks,
                        NewRemarks = remarks,
                        ChangeReason = correctionReason,
                        ChangedByUserId = access.UserId,
                        ChangedAtUtc = now
                    });
                    record.Status = input.Status;
                    record.Remarks = remarks;
                    record.UpdatedByUserId = access.UserId;
                    record.UpdatedAtUtc = now;
                }
            }, ct);
        }

        private async Task WriteAttendanceAsync(ClaimsPrincipal actor, int classId,
            Func<ApplicationDbContext, TeacherAccess, Task> action, CancellationToken ct)
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            if (actor.Identity?.IsAuthenticated != true)
                throw new UnauthorizedAccessException("Sign in as an approved teacher.");
            var access = await RequireTeacherAsync(actor, classId, db, users, ct);
            if (await ReadAttendancePolicyAsync(db, classId, ct) is null)
                throw new InvalidOperationException("Ask the administrator to assign a published attendance policy to this class.");
            await action(db, access);
            try
            {
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
            }
            catch (DbUpdateException ex)
            {
                throw new InvalidOperationException("Attendance could not be saved. Refresh the page and try again.", ex);
            }
        }

        private static string? CleanAttendanceText(string? value, int maximumLength)
        {
            value = value?.Trim();
            if (string.IsNullOrEmpty(value)) return null;
            if (value.Length > maximumLength)
                throw new InvalidOperationException($"Text cannot exceed {maximumLength} characters.");
            return value;
        }
    }
}
