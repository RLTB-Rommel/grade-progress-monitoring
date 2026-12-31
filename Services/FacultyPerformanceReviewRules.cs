using System;
using System.Collections.Generic;
using System.Linq;

namespace GradeProgressMonitoring.Services;

// These are reporting fields, not institutional rating or approval rules.
public sealed record IpcrWorkTarget(string Key, string Category, string Role, string Objective,
    string Measure, string Commitment, decimal? Planned, string? Unit, string? ExpectedEvidence);
public sealed record IpcrWorkLog(DateOnly Date, string Accomplishment, string? Evidence);
public sealed record IpcrWorkProgress(IpcrWorkTarget Target, string Status, decimal? Actual,
    IReadOnlyList<IpcrWorkLog> Logs, IReadOnlyList<string> SourceKeys);
public sealed record IpcrSource(string Key, DateOnly Date, string Kind, string ClassLabel, string Description);
public sealed record IpcrReviewState(IReadOnlyList<IpcrWorkTarget> CustomTargets, IReadOnlyList<IpcrWorkProgress> Progress);
public sealed record IpcrWorkspace(TeacherAssessmentService.PerformanceDraft Draft, int Revision,
    IpcrReviewState State, IReadOnlyList<IpcrSource> Sources, DateOnly AsOf);

public static class FacultyPerformanceReviewRules
{
    public static IReadOnlyList<string> Categories { get; } = Array.AsReadOnly(new[] {
        "Administrative functions", "Teaching and academic support", "Research",
        "Extension and community service", "Other assigned functions"
    });
    public static IReadOnlyList<string> Statuses { get; } = Array.AsReadOnly(new[] {
        "Not started", "In progress", "Completed", "Not applicable"
    });
    public static IpcrReviewState Empty() => new(Array.Empty<IpcrWorkTarget>(), Array.Empty<IpcrWorkProgress>());
    public static DateOnly PhilippineToday() => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
    public static DateOnly Start(int year, int half) => new(year, half == 1 ? 1 : 7, 1);
    public static bool IsInPeriod(DateOnly date, int year, int half) =>
        date >= Start(year, half) && date < Start(year, half).AddMonths(6);

    public static IReadOnlyList<IpcrWorkTarget> CurrentTargets(TeacherAssessmentService.PerformanceDraft draft,
        IReadOnlyList<IpcrWorkTarget> custom) =>
        draft.Targets.Select(t => new IpcrWorkTarget("ref:" + t.IndicatorId,
            FacultyPerformanceCatalog.Groups.FirstOrDefault(g => g.Id == t.GroupId)?.Label ?? t.GroupId,
            "", t.IndicatorId, t.Measure, t.Commitment, null, null, null))
            .Concat(custom).ToList();

    public static IpcrWorkProgress? ForTarget(IpcrReviewState state, IpcrWorkTarget target) =>
        state.Progress.FirstOrDefault(p => p.Target == target);

    public static bool HasProgress(IpcrWorkProgress p) => p.Status != "Not started" || p.Actual.HasValue ||
        p.Logs.Count != 0 || p.SourceKeys.Count != 0;
    public static bool IsCurrent(IpcrWorkProgress p, IReadOnlyList<IpcrWorkTarget> targets) =>
        targets.Any(t => t == p.Target);

    private static string? Clean(string? val, int max, bool required = false)
    {
        val = val?.Trim();
        if (string.IsNullOrWhiteSpace(val))
        {
            if (required) throw new InvalidOperationException("Please complete all required target and accomplishment fields.");
            return null;
        }
        if (val.Length > max || val.Any(c => char.IsControl(c) && c != '\r' && c != '\n' && c != '\t'))
            throw new InvalidOperationException($"Text must be no more than {max} characters and contain valid text.");
        return val;
    }

    public static IReadOnlyList<IpcrWorkTarget> ValidateCustom(IReadOnlyList<IpcrWorkTarget> targets)
    {
        if (targets.Count > 30) throw new InvalidOperationException("A reporting period supports up to 30 additional targets.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<IpcrWorkTarget>();
        foreach (var t in targets)
        {
            if (t is null || t.Key is null || !t.Key.StartsWith("custom:", StringComparison.Ordinal) ||
                !Guid.TryParseExact(t.Key["custom:".Length..], "N", out _) || !seen.Add(t.Key) ||
                !Categories.Contains(t.Category))
                throw new InvalidOperationException("Invalid or duplicate additional target.");
            if (t.Planned.HasValue && (t.Planned.Value <= 0 || t.Planned.Value > 1000000000m))
                throw new InvalidOperationException("Enter a positive planned quantity, or leave it blank.");
            var unit = Clean(t.Unit, 80, t.Planned.HasValue);
            if (!t.Planned.HasValue && unit is not null)
                throw new InvalidOperationException("Enter a planned quantity together with its unit, or leave both blank.");
            result.Add(new(t.Key, t.Category, Clean(t.Role, 150) ?? "", Clean(t.Objective, 250, true)!,
                Clean(t.Measure, 500, true)!, Clean(t.Commitment, 750, true)!, t.Planned, unit,
                Clean(t.ExpectedEvidence, 500)));
        }
        return result;
    }

    // Only active, exact target snapshots can acquire new progress.
    // A changed or removed target retains its prior progress, excluded from current reporting,
    // until the teacher explicitly reviews and attaches it to the revised commitment.
    public static IReadOnlyList<IpcrWorkProgress> ValidateProgress(IReadOnlyList<IpcrWorkProgress> submitted,
        IReadOnlyList<IpcrWorkProgress> prior, IReadOnlyList<IpcrWorkTarget> current,
        IReadOnlyList<IpcrSource> sources, int year, int half, DateOnly asOf)
    {
        if (submitted.Count > 100 || prior.Count > 100) throw new InvalidOperationException("Too many progress records.");
        var old = prior.ToDictionary(p => p.Target.Key, StringComparer.Ordinal);
        var active = current.ToDictionary(t => t.Key, StringComparer.Ordinal);
        var validKeys = sources.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<IpcrWorkProgress>();
        foreach (var p in submitted)
        {
            if (p is null || p.Target is null || !seen.Add(p.Target.Key))
                throw new InvalidOperationException("A target can have only one progress record.");
            old.TryGetValue(p.Target.Key, out var previous);
            if (!active.TryGetValue(p.Target.Key, out var target) || target != p.Target)
            {
                // Client may omit stale records; they are retained from the database below.
                // Do not trust any changed contents submitted against an outdated target.
                if (previous is null || previous.Target != p.Target)
                    throw new InvalidOperationException("The target changed. Reload before saving its accomplishments.");
                result.Add(previous);
                continue;
            }
            if (!Statuses.Contains(p.Status) || p.Logs is null || p.SourceKeys is null ||
                p.Logs.Count > 60 || p.SourceKeys.Count > 150 ||
                p.Actual.HasValue && (!target.Planned.HasValue || p.Actual.Value < 0 || p.Actual.Value > 1000000000m))
                throw new InvalidOperationException("Invalid progress values. Numeric actuals require a planned quantity.");
            var logs = new List<IpcrWorkLog>();
            foreach (var log in p.Logs)
            {
                if (log is null || !IsInPeriod(log.Date, year, half) || log.Date > asOf)
                    throw new InvalidOperationException("Accomplishment dates must be within the reporting period and not in the future.");
                logs.Add(new(log.Date, Clean(log.Accomplishment, 1500, true)!, Clean(log.Evidence, 500)));
            }
            var keys = p.SourceKeys.Distinct(StringComparer.Ordinal).ToList();
            if (keys.Count != p.SourceKeys.Count || keys.Any(k => k is null ||
                (!validKeys.Contains(k) && !(previous?.SourceKeys.Contains(k, StringComparer.Ordinal) ?? false))))
                throw new InvalidOperationException("An evidence record is duplicate, unavailable, or outside the reporting period.");
            if (p.Status == "Completed" && logs.Count == 0 && !keys.Any(k => validKeys.Contains(k)))
                throw new InvalidOperationException("Add an accomplishment or link an available evidence record before marking completed.");
            if (p.Status == "Not applicable" && logs.Count == 0)
                throw new InvalidOperationException("Record the reason for a not-applicable target in a dated entry.");
            var clean = new IpcrWorkProgress(target, p.Status, p.Actual, logs, keys);
            if (HasProgress(clean) || previous is not null) result.Add(clean);
        }
        // Retain archived or stale records even if the UI no longer renders them.
        foreach (var p in prior)
            if (!seen.Contains(p.Target.Key)) result.Add(p);
        if (result.Count > 100) throw new InvalidOperationException("Too many saved progress records. Contact support before adding more.");
        return result;
    }
}
