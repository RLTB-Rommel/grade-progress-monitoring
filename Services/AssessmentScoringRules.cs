using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using GradeProgressMonitoring.Models;

namespace GradeProgressMonitoring.Services
{
    /// <summary>
    /// Pure calculation and deadline history validation. No score writes.
    /// Rubric and policy come from the independently approved configuration.
    /// </summary>
    public static class AssessmentScoringRules
    {
        public const decimal MaximumPoints = 1000000m;
        public const int MaximumCriteria = 40;
        public const int MaximumLateDays = 30;
        public const int MaximumDeadlineRecords = 100;
        public static readonly TimeSpan PhilippineOffset = TimeSpan.FromHours(8);

        public static List<AssessmentRubricCriterion> CreateDefaultRubric() => new()
        {
            new() { Name = "Performance & Data Collection", MaximumPoints = 30m },
            new() { Name = "Results and Discussion", MaximumPoints = 20m },
            new() { Name = "Conclusion", MaximumPoints = 20m },
            new() { Name = "Lab Assessment", MaximumPoints = 30m }
        };

        public static List<string> Validate(ComponentGradingRule rule)
        {
            var errors = new List<string>();
            if (!Enum.IsDefined(rule.EntryMode))
                errors.Add("Invalid score entry method.");

            if (rule.RubricCriteria is null)
                errors.Add("Rubric criteria cannot be null.");
            else if (rule.EntryMode == AssessmentEntryMode.Rubric)
            {
                var rows = rule.RubricCriteria;
                if (rows.Count == 0 || rows.Count > MaximumCriteria ||
                    rows.Any(r => r is null))
                    errors.Add($"Enter 1 to {MaximumCriteria} valid rubric criteria.");
                else
                {
                    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var row in rows)
                    {
                        if (string.IsNullOrWhiteSpace(row.Name) ||
                            row.Name.Length > 150 || !names.Add(row.Name.Trim()))
                            errors.Add("Rubric names must be nonempty, distinct, and at most 150 characters.");
                        if (row.MaximumPoints <= 0m || row.MaximumPoints > MaximumPoints ||
                            decimal.Round(row.MaximumPoints, 2) != row.MaximumPoints)
                            errors.Add("Each criterion requires positive points with at most two decimal places.");
                    }
                    if (rows.All(r => r.MaximumPoints > 0m && r.MaximumPoints <= MaximumPoints) &&
                        rows.Sum(r => r.MaximumPoints) > MaximumPoints)
                        errors.Add($"Total rubric points cannot exceed {MaximumPoints:0}.");
                }
            }

            var policy = rule.LateSubmission;
            if (policy is null || policy.Days is null)
                errors.Add("A valid late submission policy is required.");
            else if (policy.IsEnabled)
            {
                if (policy.Days.Count < 1 || policy.Days.Count > MaximumLateDays ||
                    policy.Days.Any(d => d is null))
                    errors.Add($"Enter 1 to {MaximumLateDays} deduction days.");
                else
                {
                    decimal previous = 0m;
                    foreach (var day in policy.Days)
                    {
                        if (day.DeductionPercent < previous ||
                            day.DeductionPercent > 100m ||
                            decimal.Round(day.DeductionPercent, 2) != day.DeductionPercent)
                            errors.Add("Daily deductions must be nondecreasing, between 0 and 100%, with at most two decimals.");
                        previous = day.DeductionPercent;
                    }
                }

                // Ensure a forfeited report really has a zero percentage and
                // a 25% deduction removes exactly 25 percentage points.
                if (rule.Base != 0m || rule.Multiplier != 100m)
                    errors.Add("Late submission deductions require multiplier 100 and base 0 so a forfeited report is truly zero.");
            }
            if (rule.ComponentType == ComponentType.Attendance &&
                (rule.EntryMode != AssessmentEntryMode.Direct || policy?.IsEnabled == true))
                errors.Add("Attendance uses its separate attendance policy, not rubrics or report deadlines.");

            return errors;
        }

        public static decimal? RequiredMaximum(ComponentGradingRule rule) =>
            rule.EntryMode == AssessmentEntryMode.Rubric
                ? rule.RubricCriteria.Sum(c => c.MaximumPoints)
                : null;

        public static bool SameSettings(ComponentGradingRule a, ComponentGradingRule b)
        {
            if (a.EntryMode != b.EntryMode || a.LateSubmission.IsEnabled != b.LateSubmission.IsEnabled)
                return false;
            if (a.EntryMode == AssessmentEntryMode.Rubric &&
                !a.RubricCriteria.Select(c => (c.Name, c.MaximumPoints))
                    .SequenceEqual(b.RubricCriteria.Select(c => (c.Name, c.MaximumPoints))))
                return false;
            return !a.LateSubmission.IsEnabled ||
                a.LateSubmission.Days.Select(d => d.DeductionPercent)
                    .SequenceEqual(b.LateSubmission.Days.Select(d => d.DeductionPercent));
        }

        public sealed record ReportScore(
            decimal? EarnedPoints,
            decimal MaximumPoints,
            int DaysLate,
            decimal DeductionPercent,
            decimal DeductionPoints,
            bool Forfeited,
            decimal FinalRawScore);

        public static int CalendarDaysLate(DateTimeOffset effectiveDeadline,
            DateTimeOffset submittedAt)
        {
            if (submittedAt <= effectiveDeadline)
                return 0;

            // Philippine calendar days, including weekends/holidays.
            // A submission after the cutoff on the same date is day 1.
            var dueDate = effectiveDeadline.ToOffset(PhilippineOffset).Date;
            var submittedDate = submittedAt.ToOffset(PhilippineOffset).Date;
            return Math.Max(1, (submittedDate - dueDate).Days);
        }

        // A null direct score or any missing criterion means pending, not zero.
        // A non-submission is not a fabricated submission date: its eventual
        // zero must be recorded explicitly by the authorized scoring workflow.
        public static ReportScore? Calculate(ComponentGradingRule rule,
            decimal maximum, decimal? directScore,
            IReadOnlyList<decimal?>? rubricScores,
            DateTimeOffset? effectiveDeadline, DateTimeOffset? submittedAt)
        {
            if (!rule.IsEnabled || rule.ComponentType == ComponentType.Attendance)
                throw new InvalidOperationException("Select an enabled manual scoring component.");
            var errors = Validate(rule);
            if (errors.Count > 0)
                throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
            if (maximum <= 0m || maximum > MaximumPoints || decimal.Round(maximum, 2) != maximum)
                throw new InvalidOperationException("Invalid confirmed assessment maximum.");

            decimal? earned = null;
            if (rule.EntryMode == AssessmentEntryMode.Rubric)
            {
                if (maximum != RequiredMaximum(rule))
                    throw new InvalidOperationException("Assessment maximum must equal the approved rubric total.");
                if (directScore.HasValue)
                    throw new InvalidOperationException("Enter criterion scores rather than a direct score.");
                if (rubricScores is not null)
                {
                    if (rubricScores.Count != rule.RubricCriteria.Count)
                        throw new InvalidOperationException("One score per approved rubric criterion is required.");
                    for (int i = 0; i < rubricScores.Count; i++)
                    {
                        if (rubricScores[i] is decimal value)
                            ValidatePoints(value, rule.RubricCriteria[i].MaximumPoints);
                    }
                    if (rubricScores.All(v => v.HasValue))
                        earned = rubricScores.Sum(v => v!.Value);
                }
            }
            else
            {
                if (rubricScores is not null)
                    throw new InvalidOperationException("Use direct raw score encoding.");
                if (directScore.HasValue)
                {
                    ValidatePoints(directScore.Value, maximum);
                    earned = directScore.Value;
                }
            }

            int late = 0;
            decimal deductionPercent = 0m;
            bool forfeited = false;
            if (rule.LateSubmission.IsEnabled)
            {
                if (!effectiveDeadline.HasValue)
                    throw new InvalidOperationException("Record an effective submission deadline first.");
                if (!submittedAt.HasValue)
                    return null;
                late = CalendarDaysLate(effectiveDeadline.Value, submittedAt.Value);
                forfeited = late > rule.LateSubmission.Days.Count;
                deductionPercent = forfeited ? 100m :
                    late == 0 ? 0m : rule.LateSubmission.Days[late - 1].DeductionPercent;
            }

            // A confirmed late submission beyond the forfeiture threshold is
            // zero even if the teacher has not scored the report's criteria.
            // Otherwise incomplete scores remain pending.
            if (!forfeited && !earned.HasValue)
                return null;

            decimal deduction = forfeited ? maximum :
                decimal.Round(maximum * deductionPercent / 100m, 2, MidpointRounding.AwayFromZero);
            decimal final = forfeited ? 0m : Math.Max(0m, earned!.Value - deduction);
            return new ReportScore(earned, maximum, late, deductionPercent, deduction, forfeited, final);
        }

        private static void ValidatePoints(decimal score, decimal max)
        {
            if (score < 0m || score > max || decimal.Round(score, 2) != score)
                throw new InvalidOperationException($"Score must be between 0 and {max:0.##}, with at most two decimals.");
        }

        // The first entry is the original deadline. Later entries are strictly
        // later deadlines, with a reason, recorded actor, and active revision.
        public static IReadOnlyList<AssessmentDeadlineRecord> ReadDeadlineHistory(string? json)
        {
            if (json is null)
                return Array.Empty<AssessmentDeadlineRecord>();
            if (string.IsNullOrWhiteSpace(json) || json.Length > 200000)
                throw new InvalidOperationException("Invalid deadline history. Administrative review is required.");

            List<AssessmentDeadlineRecord>? records;
            try { records = JsonSerializer.Deserialize<List<AssessmentDeadlineRecord>>(json); }
            catch (JsonException ex)
            {
                throw new InvalidOperationException("Invalid deadline history. Administrative review is required.", ex);
            }

            if (records is null || records.Count == 0 || records.Count > MaximumDeadlineRecords)
                throw new InvalidOperationException("Invalid deadline history.");

            for (int i = 0; i < records.Count; i++)
            {
                var r = records[i];
                if (r is null || r.DeadlineUtc.Offset != TimeSpan.Zero ||
                    r.RecordedAtUtc.Offset != TimeSpan.Zero ||
                    r.DeadlineUtc == default || r.RecordedAtUtc == default ||
                    string.IsNullOrWhiteSpace(r.RecordedByUserId) ||
                    r.RecordedByUserId.Length > 450 || r.RevisionId <= 0 ||
                    string.IsNullOrWhiteSpace(r.Reason) || r.Reason.Length > 1000 ||
                    (i > 0 && (r.DeadlineUtc <= records[i - 1].DeadlineUtc ||
                               r.RecordedAtUtc < records[i - 1].RecordedAtUtc)))
                    throw new InvalidOperationException("Invalid deadline history entry.");
            }
            return records;
        }

        public static void ValidateDeadlineAppend(string? originalJson, string? updatedJson)
        {
            var oldRecords = ReadDeadlineHistory(originalJson);
            var newRecords = ReadDeadlineHistory(updatedJson);
            if (newRecords.Count != oldRecords.Count + 1 ||
                !oldRecords.SequenceEqual(newRecords.Take(oldRecords.Count)))
                throw new InvalidOperationException("Deadline history is append-only. Record a new extension with justification.");
        }
    }
}
