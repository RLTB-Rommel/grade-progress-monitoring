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

namespace GradeProgressMonitoring.Services;

public sealed partial class TeacherAssessmentService
{
    public static IReadOnlyList<string> ConsultationActions { get; } = Array.AsReadOnly(new[]
    {
        "Consultation requested", "Consultation completed", "Academic support plan",
        "Referred to academic adviser", "Referred to guidance / registrar", "Follow-up completed"
    });

    public sealed record ConsultationLine(DateOnly OccurredOn, string Action, string? FollowUp, DateTime RecordedAtUtc);
    public sealed record ConsultationPageData(string SubjectCode, string SubjectTitle,
        string StudentNo, string StudentName, IReadOnlyList<ConsultationLine> History);

    public async Task<ConsultationPageData> ReadConsultationsAsync(ClaimsPrincipal actor, int classId,
        int enrollmentId, CancellationToken ct = default)
    {
        if (actor.Identity?.IsAuthenticated != true) throw new UnauthorizedAccessException();
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var access = await RequireTeacherAsync(actor, classId, db, users, ct);
        var enrollment = await db.Enrollments.AsNoTracking()
            .SingleOrDefaultAsync(e => e.EnrollmentId == enrollmentId && e.ClassOfferingId == classId, ct)
            ?? throw new UnauthorizedAccessException();
        var rows = await db.StudentAcademicConsultations.AsNoTracking()
            .Where(r => r.ClassOfferingId == classId && r.EnrollmentId == enrollmentId)
            .OrderByDescending(r => r.OccurredOn).ThenByDescending(r => r.Id)
            .Select(r => new ConsultationLine(r.OccurredOn, r.Action, r.FollowUp, r.RecordedAtUtc)).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(access.Offering.SubjectCode, access.Offering.SubjectTitle,
            enrollment.StudentNo, enrollment.StudentName, rows);
    }

    public async Task AddConsultationAsync(ClaimsPrincipal actor, int classId,
        int enrollmentId, DateOnly occurred, string action, string? followUp, CancellationToken ct = default)
    {
        if (actor.Identity?.IsAuthenticated != true) throw new UnauthorizedAccessException();
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var access = await RequireTeacherAsync(actor, classId, db, users, ct);
        if (!await db.Enrollments.AsNoTracking().AnyAsync(e =>
            e.EnrollmentId == enrollmentId && e.ClassOfferingId == classId, ct))
            throw new UnauthorizedAccessException();
        if (occurred == default || occurred > AcademicRiskRules.PhilippineDate(DateTimeOffset.UtcNow) ||
            !ConsultationActions.Contains(action) || followUp?.Trim().Length > 500)
            throw new InvalidOperationException("Enter a valid action, actual date, and short academic follow-up.");
        var row = new StudentAcademicConsultation
        {
            ClassOfferingId = classId, EnrollmentId = enrollmentId, RecordedByUserId = access.UserId,
            OccurredOn = occurred, Action = action,
            FollowUp = string.IsNullOrWhiteSpace(followUp) ? null : followUp.Trim(), RecordedAtUtc = DateTime.UtcNow
        };
        db.StudentAcademicConsultations.Add(row);
        db.AuthorizeAcademicConsultation(row);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }
}
