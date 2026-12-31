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
        public sealed record FacultyMeetingInfo(int MeetingId, int Revision, FacultyMeetingMode Mode, string? Accomplishment);
        public sealed record IfarActivityChoice(int ItemId, string Label, string Title);
        public sealed record IfarMeetingRow(int MeetingId, int ClassId, DateOnly Date, TimeOnly Start, TimeOnly End,
            string SubjectCode, string SubjectTitle, string Section, string Term, string SchoolYear,
            FacultyMeetingMode? Mode, string? Accomplishment, int Revision);
        public sealed record IfarMonthData(string InstructorName, string College, string Department,
            int Year, int Month, IReadOnlyList<IfarMeetingRow> Meetings, string? FacultyPosition, IReadOnlyList<DevelopmentCompletion> DevelopmentCompletions);

        private static FacultyMeetingReport NewFacultyMeetingReport(AttendanceMeeting meeting, string actorId,
            int revision, FacultyMeetingMode mode, string? accomplishment, DateTime at)
        {
            if (!Enum.IsDefined(mode)) throw new InvalidOperationException("Choose face-to-face or online class.");
            return new FacultyMeetingReport
            {
                ClassOfferingId = meeting.ClassOfferingId, AttendanceMeetingId = meeting.Id,
                Revision = revision, Mode = mode, Accomplishment = CleanAttendanceText(accomplishment, 1000),
                RecordedByUserId = actorId, RecordedAtUtc = at
            };
        }

        private static async Task<List<FacultyMeetingInfo>> ReadFacultyMeetingInfosAsync(ApplicationDbContext db, int classId, CancellationToken ct)
        {
            var records = await db.FacultyMeetingReports.AsNoTracking()
                .Where(r => r.ClassOfferingId == classId).ToListAsync(ct);
            return records.GroupBy(r => r.AttendanceMeetingId).Select(g => g.OrderByDescending(r => r.Revision).First())
                .Select(r => new FacultyMeetingInfo(r.AttendanceMeetingId, r.Revision, r.Mode, r.Accomplishment)).ToList();
        }

        private static async Task<List<IfarActivityChoice>> ReadIfarActivityChoicesAsync(ApplicationDbContext db, int classId, CancellationToken ct)
        {
            var componentIds = await db.GradingComponents.AsNoTracking().Where(c => c.ClassOfferingId == classId &&
                c.ComponentType == ComponentType.Activity).Select(c => c.GradingComponentId).ToListAsync(ct);
            var items = await db.ComponentItems.AsNoTracking()
                .Where(i => componentIds.Contains(i.GradingComponentId) && i.WeeklyStatus == WeeklyActivityStatus.ActivityConducted
                    && i.ActivityTitle != null && i.ActivityTitle != "")
                .OrderBy(i => i.OrderNo).ThenBy(i => i.ComponentItemId).ToListAsync(ct);
            return items.Select(i => new IfarActivityChoice(i.ComponentItemId, i.Label, i.ActivityTitle!)).ToList();
        }

        public Task SaveFacultyMeetingReportAsync(ClaimsPrincipal actor, int classId, int meetingId,
            int expectedRevision, FacultyMeetingMode mode, string? accomplishment, CancellationToken ct = default)
        {
            return WriteAttendanceAsync(actor, classId, async (db, access) =>
            {
                var meeting = await db.AttendanceMeetings.AsNoTracking().SingleOrDefaultAsync(m =>
                    m.Id == meetingId && m.ClassOfferingId == classId, ct);
                if (meeting is null || meeting.Status != AttendanceMeetingStatus.Conducted)
                    throw new InvalidOperationException("Only a conducted meeting can have an accomplishment.");
                var prior = await db.FacultyMeetingReports.AsNoTracking().Where(r => r.AttendanceMeetingId == meetingId &&
                    r.ClassOfferingId == classId).OrderByDescending(r => r.Revision).FirstOrDefaultAsync(ct);
                if ((prior?.Revision ?? 0) != expectedRevision)
                    throw new InvalidOperationException("The meeting report changed. Refresh before saving.");
                var report = NewFacultyMeetingReport(meeting, access.UserId, expectedRevision + 1,
                    mode, accomplishment, DateTime.UtcNow);
                if (prior is not null && prior.Mode == report.Mode && prior.Accomplishment == report.Accomplishment) return;
                db.FacultyMeetingReports.Add(report);
            }, ct);
        }

        public async Task<IfarMonthData> GetMonthlyIfarAsync(ClaimsPrincipal actor, int year, int month, CancellationToken ct = default)
        {
            if (year < 2000 || year > 2099 || month < 1 || month > 12)
                throw new InvalidOperationException("Select a valid month and year.");
            var userId = actor.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (actor.Identity?.IsAuthenticated != true || !actor.IsInRole("Teacher") || string.IsNullOrWhiteSpace(userId))
                throw new UnauthorizedAccessException("An approved teacher account is required.");
            await using var scope = _scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var account = await users.FindByIdAsync(userId);
            if (account is null || !await users.IsInRoleAsync(account, "Teacher") ||
                (users.SupportsUserLockout && await users.IsLockedOutAsync(account)))
                throw new UnauthorizedAccessException("Your teacher account is not active.");
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var teacher = await db.TeacherProfiles.AsNoTracking().Where(t => t.UserId == userId &&
                t.ApprovalStatus == TeacherApprovalStatus.Approved && t.Department.IsActive && t.Department.College.IsActive)
                .Select(t => new { t.Id, t.FullName, Department = t.Department.Name, College = t.Department.College.Name,
                    FacultyPosition = EF.Property<string?>(t, "FacultyPosition") })
                .SingleOrDefaultAsync(ct);
            if (teacher is null) throw new UnauthorizedAccessException("An approved teacher profile is required.");
            var offerings = await db.ClassOfferings.AsNoTracking().Where(o => o.TeacherProfileId == teacher.Id).ToListAsync(ct);
            var byOffering = offerings.ToDictionary(o => o.ClassOfferingId);
            var ids = byOffering.Keys.ToList();
            var start = new DateOnly(year, month, 1);
            var end = start.AddMonths(1);
            var meetings = await db.AttendanceMeetings.AsNoTracking()
                .Where(m => ids.Contains(m.ClassOfferingId) && m.Status == AttendanceMeetingStatus.Conducted &&
                    m.MeetingDate >= start && m.MeetingDate < end)
                .OrderBy(m => m.MeetingDate).ThenBy(m => m.StartTime).ThenBy(m => m.Id).ToListAsync(ct);
            if (meetings.Count > 500) throw new InvalidOperationException("This month's report exceeds 500 meetings. Contact support.");
            var meetingIds = meetings.Select(m => m.Id).ToList();
            var reports = await db.FacultyMeetingReports.AsNoTracking()
                .Where(r => ids.Contains(r.ClassOfferingId) && meetingIds.Contains(r.AttendanceMeetingId)).ToListAsync(ct);
            var latest = reports.GroupBy(r => r.AttendanceMeetingId).ToDictionary(g => g.Key,
                g => g.OrderByDescending(r => r.Revision).First());
            var rows = meetings.Select(m =>
            {
                var o = byOffering[m.ClassOfferingId];
                latest.TryGetValue(m.Id, out var report);
                return new IfarMeetingRow(m.Id, o.ClassOfferingId, m.MeetingDate, m.StartTime, m.EndTime,
                    o.SubjectCode, o.SubjectTitle, o.CourseYearSection, Convert.ToString(o.Term) ?? "",
                    Convert.ToString(o.SchoolYear) ?? "", report?.Mode, report?.Accomplishment, report?.Revision ?? 0);
            }).ToList();
            var training = await ReadDevelopmentCompletionsAsync(db, teacher.Id, start, end, ct);
            await transaction.CommitAsync(ct);
            return new IfarMonthData(teacher.FullName, teacher.College, teacher.Department, year, month, rows, teacher.FacultyPosition, training);
        }
    }
}
