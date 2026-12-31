using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using GradeProgressMonitoring.Data;
using GradeProgressMonitoring.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GradeProgressMonitoring.Services;

public sealed partial class TeacherAssessmentService
{
    public sealed record TermHistoryLine(int SchoolYearStart, string Term, int EnrolledUnits100,
        int? FailedUnits100, int? FailedSubjects, int? OfficiallyDroppedSubjects,
        VerifiedAcademicStatus StatusDuringTerm, VerifiedAcademicStatus ConfirmedOutcome,
        VerifiedHistoryAnswer PriorWarning, VerifiedHistoryAnswer PriorProbation,
        DateOnly VerifiedOn, RetentionAssessment Review);

    public sealed record RetentionSummary(TermHistoryLine? CurrentTerm,
        IReadOnlyList<TermHistoryLine> History, string? CurrentGradeSignal,
        AcademicRiskLevel? AdditionalRisk, IReadOnlyList<string> Signals, IReadOnlyList<string> Gaps);

    public sealed record RetentionAdminData(string StudentUserId, string StudentNumber, string StudentName,
        RetentionPolicy Policy, IReadOnlyList<StudentAcademicTermSnapshot> History);

    public sealed record RetentionAdminInput(string StudentNumber, int SchoolYearStart, string Term,
        decimal EnrolledUnits, decimal? FailedUnits, int? FailedSubjects, int? OfficiallyDroppedSubjects,
        VerifiedAcademicStatus StatusDuringTerm, VerifiedAcademicStatus ConfirmedOutcome,
        VerifiedHistoryAnswer PriorWarning, VerifiedHistoryAnswer PriorProbation, DateOnly VerifiedOn,
        string RegistrarReference, bool Confirmed, string? ChangeReason, bool Withdraw);

    public sealed record OwnRetentionData(string StudentNumber, string StudentName,
        RetentionPolicy Policy, IReadOnlyList<TermHistoryLine> History);

    // Optional configuration section AcademicRetention in appsettings.json.
    // Invalid overrides fail closed to human policy review, never silent thresholds.
    private static RetentionPolicy ReadRetentionPolicy(IServiceProvider services)
    {
        var config = services.GetRequiredService<IConfiguration>().GetSection("AcademicRetention");
        decimal Read(string key, decimal fallback)
        {
            var value = config[key];
            return value is null ? fallback :
                decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) ? n : -1m;
        }
        return new(Read("WarningMaxUnits", RetentionPolicy.Default.WarningMax),
            Read("ProbationMaxUnits", RetentionPolicy.Default.ProbationMax),
            Read("DismissalMinUnits", RetentionPolicy.Default.DismissalMin),
            config["PolicyReference"] ?? RetentionPolicy.Default.Reference);
    }

    private static List<StudentAcademicTermSnapshot> ActiveTermHistory(IEnumerable<StudentAcademicTermSnapshot> rows,
        DateOnly today) => rows.GroupBy(r => (r.SchoolYearStart, r.Term))
        .Select(g => g.OrderByDescending(r => r.Revision).First())
        .Where(r => !r.Withdrawn && r.VerifiedOn != default && r.VerifiedOn <= today &&
            AcademicRetentionRules.Terms.Contains(r.Term))
        .OrderByDescending(r => r.SchoolYearStart)
        .ThenByDescending(r => AcademicRetentionRules.TermOrder(r.Term)).ToList();

    private static TermHistoryLine ToTermHistory(StudentAcademicTermSnapshot r, RetentionPolicy policy) =>
        new(r.SchoolYearStart, r.Term, r.EnrolledUnits100, r.FailedUnits100, r.FailedSubjects,
            r.OfficiallyDroppedSubjects, r.StatusDuringTerm, r.ConfirmedOutcome, r.PriorWarning,
            r.PriorProbation, r.VerifiedOn, AcademicRetentionRules.Assess(r, policy));

    // Teacher receives only verified aggregate summaries for their roster,
    // never other instructors' grade details, private source references or audit notes.
    private static RetentionSummary BuildRetentionSummary(IEnumerable<StudentAcademicTermSnapshot> rows,
        ClassOffering offering, bool? passing, RetentionPolicy policy, DateOnly today)
    {
        var year = AcademicRetentionRules.ParseSchoolYear(offering.SchoolYear);
        var signals = new List<string>();
        var gaps = new List<string>();
        var term = offering.Term;
        var history = year.HasValue && AcademicRetentionRules.Terms.Contains(term)
            ? ActiveTermHistory(rows, today).Where(r =>
                AcademicRetentionRules.AtOrBefore(r.SchoolYearStart, r.Term, year.Value, term)).ToList()
            : new List<StudentAcademicTermSnapshot>();
        var current = history.FirstOrDefault(r => r.SchoolYearStart == year && r.Term == term);
        AcademicRiskLevel? risk = null;
        void Raise(AcademicRiskLevel level, string signal)
        {
            if (risk is null || level > risk.Value) risk = level;
            signals.Add(signal);
        }
        if (!policy.IsValid)
            gaps.Add("Retention thresholds require policy clarification");
        string? gradeSignal = passing == false
            ? $"This class is currently below passing ({offering.Units:0.##} subject units); not a final failure."
            : null;
        if (current is null)
            gaps.Add("No verified academic status for this offering's semester");
        else
        {
            if (current.StatusDuringTerm == VerifiedAcademicStatus.Unknown)
                gaps.Add("Official warning / probation status during this term not confirmed");
            if (!current.FailedUnits100.HasValue)
                gaps.Add("Complete final term grades not yet verified");
            if (current.PriorWarning == VerifiedHistoryAnswer.Unknown ||
                current.PriorProbation == VerifiedHistoryAnswer.Unknown)
                gaps.Add("Earlier warning / probation history not fully verified");
            if (current.StatusDuringTerm == VerifiedAcademicStatus.PermanentlyDismissed ||
                current.ConfirmedOutcome == VerifiedAcademicStatus.PermanentlyDismissed)
                Raise(AcademicRiskLevel.Priority, "Registrar-confirmed dismissal status recorded; coordinate with the registrar.");
            else if (current.StatusDuringTerm == VerifiedAcademicStatus.Probation)
                Raise(passing == false ? AcademicRiskLevel.Priority : AcademicRiskLevel.Monitor,
                    passing == false ? "Currently below passing during confirmed probation; urgent consultation."
                    : "Confirmed probation during this term; follow up.");
            else if (current.StatusDuringTerm == VerifiedAcademicStatus.Warning)
                Raise(AcademicRiskLevel.Monitor, "Verified academic warning during this term.");
            if (current.ConfirmedOutcome == VerifiedAcademicStatus.Probation)
                Raise(AcademicRiskLevel.Priority, "Confirmed probation outcome for this term.");
            else if (current.ConfirmedOutcome == VerifiedAcademicStatus.Warning)
                Raise(AcademicRiskLevel.Monitor, "Confirmed academic warning outcome for this term.");
            if (current.FailedUnits100.HasValue)
            {
                var review = AcademicRetentionRules.Assess(current, policy);
                if (review.Level is RetentionReviewLevel.DismissalReview or RetentionReviewLevel.ProbationReview or RetentionReviewLevel.PolicyClarification)
                    Raise(AcademicRiskLevel.Priority, AcademicRetentionRules.ReviewLabel(review.Level) + " — " + review.Reason);
                else if (review.Level == RetentionReviewLevel.WarningReview)
                    Raise(AcademicRiskLevel.Monitor, review.Reason);
            }
            if (current.OfficiallyDroppedSubjects is > 0)
                Raise(AcademicRiskLevel.Monitor, "Officially dropped subjects recorded; dean review under Article 277.");
        }
        return new(current is null ? null : ToTermHistory(current, policy),
            history.Select(r => ToTermHistory(r, policy)).ToList(), gradeSignal, risk, signals, gaps);
    }

    public async Task<RetentionAdminData> FindRetentionStudentAsync(ClaimsPrincipal actor,
        string studentNumber, CancellationToken ct = default)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await RequireResidencyAdministratorAsync(actor, users);
        var identity = await ResolveResidencyStudentAsync(db, users, studentNumber, ct);
        var rows = await db.StudentAcademicTermSnapshots.AsNoTracking()
            .Where(r => r.StudentUserId == identity.UserId && r.StudentNumber == identity.Number)
            .OrderByDescending(r => r.SchoolYearStart).ThenByDescending(r => r.Revision).ToListAsync(ct);
        await tx.CommitAsync(ct);
        return new(identity.UserId, identity.Number, identity.Name, ReadRetentionPolicy(scope.ServiceProvider), rows);
    }

    public async Task SaveRetentionTermAsync(ClaimsPrincipal actor, RetentionAdminInput input,
        string expectedStudentUserId, int? expectedLatestId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var actorId = await RequireResidencyAdministratorAsync(actor, users);
        var identity = await ResolveResidencyStudentAsync(db, users, input.StudentNumber, ct);
        if (!string.Equals(identity.UserId, expectedStudentUserId, StringComparison.Ordinal))
            throw new InvalidOperationException("Student link changed. Find the student again.");
        var prior = await db.StudentAcademicTermSnapshots.AsNoTracking()
            .Where(r => r.StudentUserId == identity.UserId && r.StudentNumber == identity.Number &&
                r.SchoolYearStart == input.SchoolYearStart && r.Term == input.Term)
            .OrderByDescending(r => r.Revision).FirstOrDefaultAsync(ct);
        if (prior?.Id != expectedLatestId)
            throw new InvalidOperationException("The term record changed. Reload before saving.");
        if (input.Withdraw && (prior is null || prior.Withdrawn))
            throw new InvalidOperationException("No active verification to withdraw.");
        if (!input.Withdraw && !input.Confirmed)
            throw new InvalidOperationException("Confirm the actual official record before saving.");
        var reason = (input.ChangeReason ?? "").Trim();
        if (prior is not null && (reason.Length == 0 || reason.Length > 500))
            throw new InvalidOperationException("Provide a reason for the revision or withdrawal.");

        var row = new StudentAcademicTermSnapshot
        {
            StudentUserId = identity.UserId, StudentNumber = identity.Number,
            SchoolYearStart = input.SchoolYearStart, Term = input.Term,
            Revision = checked((prior?.Revision ?? 0) + 1),
            EnrolledUnits100 = input.Withdraw ? prior!.EnrolledUnits100 : AcademicRetentionRules.ToUnits100(input.EnrolledUnits),
            FailedUnits100 = input.Withdraw ? prior!.FailedUnits100 :
                input.FailedUnits.HasValue ? AcademicRetentionRules.ToUnits100(input.FailedUnits.Value) : null,
            FailedSubjects = input.Withdraw ? prior!.FailedSubjects : input.FailedSubjects,
            OfficiallyDroppedSubjects = input.Withdraw ? prior!.OfficiallyDroppedSubjects : input.OfficiallyDroppedSubjects,
            StatusDuringTerm = input.Withdraw ? prior!.StatusDuringTerm : input.StatusDuringTerm,
            ConfirmedOutcome = input.Withdraw ? prior!.ConfirmedOutcome : input.ConfirmedOutcome,
            PriorWarning = input.Withdraw ? prior!.PriorWarning : input.PriorWarning,
            PriorProbation = input.Withdraw ? prior!.PriorProbation : input.PriorProbation,
            VerifiedOn = input.Withdraw ? prior!.VerifiedOn : input.VerifiedOn,
            RegistrarReference = input.Withdraw ? prior!.RegistrarReference : (input.RegistrarReference ?? "").Trim(),
            ChangeReason = prior is null ? null : reason, Withdrawn = input.Withdraw,
            RecordedByUserId = actorId, RecordedAtUtc = DateTime.UtcNow
        };
        if (prior is not null && row.RecordedAtUtc <= prior.RecordedAtUtc)
            throw new InvalidOperationException("The revision must be later than the previous verification.");
        AcademicRetentionRules.Validate(row, AcademicRiskRules.PhilippineDate(DateTimeOffset.UtcNow));
        db.StudentAcademicTermSnapshots.Add(row);
        db.AuthorizeAcademicTermSnapshot(row);
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateException ex)
        { throw new InvalidOperationException("Unable to confirm the save. Reload the official record before retrying.", ex); }
    }

    public async Task<OwnRetentionData> ReadOwnRetentionAsync(ClaimsPrincipal actor, CancellationToken ct = default)
    {
        if (actor.Identity?.IsAuthenticated != true || !actor.IsInRole("Student"))
            throw new UnauthorizedAccessException();
        await using var scope = _scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var id = users.GetUserId(actor);
        var user = string.IsNullOrWhiteSpace(id) ? null : await users.FindByIdAsync(id);
        if (user is null || !await users.IsInRoleAsync(user, "Student") ||
            (users.SupportsUserLockout && await users.IsLockedOutAsync(user)))
            throw new UnauthorizedAccessException();
        var numbers = (await db.Enrollments.AsNoTracking().Where(e => e.StudentUserId == user.Id)
            .Select(e => e.StudentNo).ToListAsync(ct))
            .Select(AcademicRiskRules.NormalizeStudentNumber).Distinct().ToList();
        if (numbers.Count != 1 || numbers[0].Length == 0)
            throw new InvalidOperationException("Claim your enrollment or resolve conflicting roster links first.");
        var identity = await ResolveResidencyStudentAsync(db, users, numbers[0], ct);
        if (identity.UserId != user.Id) throw new UnauthorizedAccessException();
        var rows = await db.StudentAcademicTermSnapshots.AsNoTracking()
            .Where(r => r.StudentUserId == identity.UserId && r.StudentNumber == identity.Number).ToListAsync(ct);
        var policy = ReadRetentionPolicy(scope.ServiceProvider);
        var history = ActiveTermHistory(rows, AcademicRiskRules.PhilippineDate(DateTimeOffset.UtcNow))
            .Select(r => ToTermHistory(r, policy)).ToList();
        await tx.CommitAsync(ct);
        return new(identity.Number, identity.Name, policy, history);
    }
}
