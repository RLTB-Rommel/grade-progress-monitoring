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

namespace GradeProgressMonitoring.Services;

public sealed partial class TeacherAssessmentService
{
    private static async Task<PerformanceDraft> ReadReviewDraftAsync(ApplicationDbContext db, int teacherId,
        FacultyProfileInfo profile, int year, int half, CancellationToken ct)
    {
        var row = await db.FacultyPerformancePlans.AsNoTracking().SingleOrDefaultAsync(p =>
            p.TeacherProfileId == teacherId && p.ReportingYear == year && p.Half == half, ct);
        return row is null
            ? new(profile, year, half, 0, FacultyPerformanceCatalog.Version, null, null, Array.Empty<PerformanceTarget>())
            : new(profile, year, half, row.Revision, row.CatalogVersion, row.ProposedRaterName, row.ProposedRaterPosition,
                JsonSerializer.Deserialize<List<PerformanceTarget>>(row.TargetsJson)
                ?? throw new InvalidOperationException("Saved reference targets could not be read."));
    }

    private static IpcrReviewState ReadReviewState(FacultyPerformanceReview? row) => row is null
        ? FacultyPerformanceReviewRules.Empty()
        : JsonSerializer.Deserialize<IpcrReviewState>(row.DataJson)
            ?? throw new InvalidOperationException("Saved IPCR progress could not be read.");

    // Evidence is calendar-period scoped and restricted to the authenticated faculty member.
    // No student names, numbers, grades or consultation notes enter the IPCR.
    private static async Task<IReadOnlyList<IpcrSource>> ReadIpcrSourcesAsync(ApplicationDbContext db, int teacherId,
        string userId, int year, int half, DateOnly asOf, CancellationToken ct)
    {
        var start = FacultyPerformanceReviewRules.Start(year, half);
        var end = start.AddMonths(6);
        var offerings = await db.ClassOfferings.AsNoTracking().Where(o => o.TeacherProfileId == teacherId)
            .Select(o => new { o.ClassOfferingId, o.SubjectCode, o.SubjectTitle, o.CourseYearSection }).ToListAsync(ct);
        var byClass = offerings.ToDictionary(o => o.ClassOfferingId);
        var ids = byClass.Keys.ToList();
        var meetings = await db.AttendanceMeetings.AsNoTracking().Where(m => ids.Contains(m.ClassOfferingId) &&
            m.Status == AttendanceMeetingStatus.Conducted && m.MeetingDate >= start &&
            m.MeetingDate < end && m.MeetingDate <= asOf).ToListAsync(ct);
        var meetingIds = meetings.Select(m => m.Id).ToList();
        var notes = await db.FacultyMeetingReports.AsNoTracking()
            .Where(r => ids.Contains(r.ClassOfferingId) && meetingIds.Contains(r.AttendanceMeetingId)).ToListAsync(ct);
        var latest = notes.GroupBy(r => r.AttendanceMeetingId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Revision).First());
        var rows = new List<IpcrSource>();
        foreach (var m in meetings)
        {
            var offering = byClass[m.ClassOfferingId];
            latest.TryGetValue(m.Id, out var report);
            rows.Add(new($"M:{m.Id}", m.MeetingDate, "Conducted class",
                $"{offering.SubjectCode} — {offering.CourseYearSection}",
                $"{m.StartTime:HH:mm}–{m.EndTime:HH:mm}; {FacultyMeetingModeLabels.Display(report?.Mode)}; " +
                (string.IsNullOrWhiteSpace(report?.Accomplishment) ? "Topic not recorded" : report!.Accomplishment)));
        }
        var consultations = await db.StudentAcademicConsultations.AsNoTracking().Where(r =>
            ids.Contains(r.ClassOfferingId) && r.RecordedByUserId == userId &&
            r.Action == "Consultation completed" && r.OccurredOn >= start &&
            r.OccurredOn < end && r.OccurredOn <= asOf)
            .Select(r => new { r.Id, r.ClassOfferingId, r.OccurredOn }).ToListAsync(ct);
        foreach (var c in consultations)
        {
            var offering = byClass[c.ClassOfferingId];
            rows.Add(new($"C:{c.Id}", c.OccurredOn, "Completed consultation",
                $"{offering.SubjectCode} — {offering.CourseYearSection}", "Completed consultation recorded in ASCEND"));
        }
        foreach (var training in await ReadDevelopmentCompletionsAsync(db, teacherId, start, end, ct))
            rows.Add(new IpcrSource(training.Key, training.Date, "Completed professional development",
                string.IsNullOrWhiteSpace(training.Provider) ? "Provider not recorded" : training.Provider,
                $"{training.Activity}; {training.CompletionNote}; Evidence: " +
                (string.IsNullOrWhiteSpace(training.EvidenceReference) ? "[NEEDS INPUT: evidence]" : training.EvidenceReference)));
        return rows.OrderByDescending(r => r.Date).ThenBy(r => r.Key, StringComparer.Ordinal).ToList();
    }

    public async Task<IpcrWorkspace> GetPerformanceReviewAsync(ClaimsPrincipal actor, int year, int half,
        CancellationToken ct = default)
    {
        CheckPerformancePeriod(year, half);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var userId = await RequireFacultyProfileActorAsync(actor, users);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var teacher = await ReadPerformanceTeacherAsync(db, userId, ct);
        var draft = await ReadReviewDraftAsync(db, teacher.Id, teacher.Profile, year, half, ct);
        var row = await db.FacultyPerformanceReviews.AsNoTracking().SingleOrDefaultAsync(r =>
            r.TeacherProfileId == teacher.Id && r.ReportingYear == year && r.Half == half, ct);
        var asOf = FacultyPerformanceReviewRules.PhilippineToday();
        var sources = await ReadIpcrSourcesAsync(db, teacher.Id, userId, year, half, asOf, ct);
        var state = ReadReviewState(row);
        await tx.CommitAsync(ct);
        return new(draft, row?.Revision ?? 0, state, sources, asOf);
    }

    public async Task<IpcrWorkspace> SavePerformanceReviewAsync(ClaimsPrincipal actor, int year, int half,
        int expectedPlanRevision, int expectedReviewRevision, IReadOnlyList<IpcrWorkTarget> customs,
        IReadOnlyList<IpcrWorkProgress> progress, CancellationToken ct = default)
    {
        CheckPerformancePeriod(year, half);
        var custom = FacultyPerformanceReviewRules.ValidateCustom(customs);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var userId = await RequireFacultyProfileActorAsync(actor, users);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var teacher = await ReadPerformanceTeacherAsync(db, userId, ct);
        var draft = await ReadReviewDraftAsync(db, teacher.Id, teacher.Profile, year, half, ct);
        var row = await db.FacultyPerformanceReviews.SingleOrDefaultAsync(r =>
            r.TeacherProfileId == teacher.Id && r.ReportingYear == year && r.Half == half, ct);
        if (draft.Revision != expectedPlanRevision || (row?.Revision ?? 0) != expectedReviewRevision)
            throw new InvalidOperationException("Targets or accomplishments changed in another session. Reload before saving.");
        if (draft.CatalogVersion != FacultyPerformanceCatalog.Version)
            throw new InvalidOperationException("This period uses an earlier target catalog. Obtain a reviewed migration.");
        var asOf = FacultyPerformanceReviewRules.PhilippineToday();
        var sources = await ReadIpcrSourcesAsync(db, teacher.Id, userId, year, half, asOf, ct);
        var prior = ReadReviewState(row);
        var current = FacultyPerformanceReviewRules.CurrentTargets(draft, custom);
        var validated = FacultyPerformanceReviewRules.ValidateProgress(progress, prior.Progress, current, sources, year, half, asOf);
        var state = new IpcrReviewState(custom, validated);
        if (row is null)
        {
            row = new() { TeacherProfileId = teacher.Id, ReportingYear = year, Half = half };
            db.FacultyPerformanceReviews.Add(row);
        }
        row.DataJson = JsonSerializer.Serialize(state);
        row.Revision++;
        row.UpdatedAtUtc = DateTime.UtcNow;
        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            throw new InvalidOperationException("The IPCR record could not be saved. Reload and try again.", ex);
        }
        return new(draft, row.Revision, state, sources, asOf);
    }
}
