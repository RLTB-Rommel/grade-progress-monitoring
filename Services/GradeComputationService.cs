using System;
using System.Collections.Generic;
using System.Linq;
using GradeProgressMonitoring.Models;

namespace GradeProgressMonitoring.Services
{
    public static class GradeComputationService
    {
        // One assessment for one student. Include ungraded items too.
        public sealed record AssessmentScore(
            int ComponentItemId,
            ComponentType ComponentType,
            string Label,
            decimal MaxScore,
            decimal? RawScore,
            AssessmentPeriod Period = AssessmentPeriod.None,
            QuizKind Kind = QuizKind.None,
            WeeklyActivityStatus WeeklyStatus = WeeklyActivityStatus.Unrecorded,
            string? ActivityTitle = null,
            IReadOnlyList<decimal?>? RubricScores = null,
            DateTimeOffset? EffectiveDeadlineUtc = null,
            DateTimeOffset? SubmittedAtUtc = null);

        public sealed record ComponentResult(
            ComponentType ComponentType,
            decimal WeightPercent,
            decimal? Percentage,
            decimal? WeightedContribution,
            bool AllRequiredScoresPresent);

        public sealed record GradeResult(
            IReadOnlyList<ComponentResult> Components,
            decimal? OverallPercent,
            string? GradeEquivalent,
            bool? IsPassing,
            bool AllRequiredScoresPresent)
        {
            // Completeness is not the same as official grade approval.
            public decimal? CompletePercent =>
                AllRequiredScoresPresent ? OverallPercent : null;
        }

        private static readonly AssessmentPeriod[] Periods =
        {
            AssessmentPeriod.Prelim,
            AssessmentPeriod.Midterm,
            AssessmentPeriod.Finals
        };

        public static GradeResult Compute(
            GradingConfigurationDefinition configuration,
            IEnumerable<AssessmentScore> assessments)
        {
            GradingConfigurationRules.ValidateOrThrow(configuration);

            ArgumentNullException.ThrowIfNull(assessments);

            var rows = assessments.ToList();
            var results = new List<ComponentResult>();

            if (rows.Any(r => r is null))
                throw new InvalidOperationException("Invalid assessment.");

            if (rows.Any(r => !Enum.IsDefined(r.ComponentType)))
                throw new InvalidOperationException("Invalid assessment component.");

            if (rows.GroupBy(r => r.ComponentItemId).Any(g => g.Count() > 1))
                throw new InvalidOperationException("Duplicate assessment.");

            foreach (var rule in configuration.Components.Where(c => c.IsEnabled))
            {
                var items = rows
                    .Where(r => r.ComponentType == rule.ComponentType)
                    .ToList();

                // Future slots and explicitly cancelled weeks are not graded.
                // Never silently hide a stored raw score in an excluded week.
                bool hasUnrecordedWeeks = false;
                if (rule.ComponentType == ComponentType.Activity)
                {
                    foreach (var item in items)
                        ValidateWeeklyActivity(item);

                    hasUnrecordedWeeks = items.Any(i =>
                        i.WeeklyStatus == WeeklyActivityStatus.Unrecorded);
                    items = items.Where(i =>
                        WeeklyActivityRules.IsConducted(i.WeeklyStatus)).ToList();
                }

                // If replacement is disabled, do not count its optional quiz.
                if (rule.ComponentType == ComponentType.Quizzes &&
                    rule.CalculationMode == GradeCalculationMode.TotalPoints)
                {
                    items = items.Where(i => i.Kind != QuizKind.Consideration)
                        .ToList();
                }

                // A direct score is earned points; a rubric supplies the ordered
                // criterion scores. Convert once into net raw points for aggregation.
                items = items.Select(item => ApplyApprovedAssessmentRules(item, rule)).ToList();

                foreach (var item in items)
                    ValidateScore(item);

                var computed = rule.CalculationMode switch
                {
                    GradeCalculationMode.WeightedExamPeriods =>
                        ComputeWeightedExams(items, rule),

                    GradeCalculationMode.QuizReplacement =>
                        ComputeQuizzes(items),

                    _ => ComputePoints(items)
                };

                decimal? percent = computed.Ratio.HasValue
                    ? computed.Ratio.Value * rule.Multiplier + rule.Base
                    : null;

                decimal? contribution = percent.HasValue
                    ? percent.Value * rule.WeightPercent / 100m
                    : null;

                results.Add(new ComponentResult(
                    rule.ComponentType,
                    rule.WeightPercent,
                    percent,
                    contribution,
                    computed.Complete && !hasUnrecordedWeeks));
            }

            // A provisional standing uses components with available scores.
            // Components with no scores are not treated as zero.
            var assessed = results
                .Where(r => r.Percentage.HasValue)
                .ToList();

            decimal assessedWeight = assessed.Sum(r => r.WeightPercent);

            decimal? overall = assessedWeight > 0m
                ? assessed.Sum(r => r.WeightedContribution!.Value)
                    * 100m / assessedWeight
                : null;

            GradeScaleEntry? equivalent = overall.HasValue
                ? configuration.GradeScale
                    .Where(s => s.MinimumPercent <= overall.Value)
                    .OrderByDescending(s => s.MinimumPercent)
                    .FirstOrDefault()
                : null;

            bool complete = results.All(r => r.AllRequiredScoresPresent);

            return new GradeResult(
                results, overall, equivalent?.Equivalent,
                equivalent?.IsPassing, complete);
        }

        public static decimal? ComputeItemPercent(
            AssessmentScore item, ComponentGradingRule rule)
        {
            if (item.ComponentType != rule.ComponentType || !rule.IsEnabled)
                throw new InvalidOperationException("Invalid component rule.");

            if (rule.Multiplier <= 0m || rule.Multiplier > 100m ||
                rule.Base < 0m || rule.Base > 100m ||
                rule.Multiplier + rule.Base != 100m)
                throw new InvalidOperationException("Invalid percentage formula.");

            if (item.ComponentType == ComponentType.Activity)
            {
                ValidateWeeklyActivity(item);
                if (!WeeklyActivityRules.IsConducted(item.WeeklyStatus))
                    return null;
            }

            var errors = AssessmentScoringRules.Validate(rule);
            if (errors.Count > 0)
                throw new InvalidOperationException(string.Join(Environment.NewLine, errors));

            item = ApplyApprovedAssessmentRules(item, rule);
            ValidateScore(item);

            return item.RawScore.HasValue
                ? item.RawScore.Value / item.MaxScore * rule.Multiplier + rule.Base
                : null;
        }

        private static void ValidateWeeklyActivity(AssessmentScore item)
        {
            if (!Enum.IsDefined(item.WeeklyStatus))
                throw new InvalidOperationException($"{item.Label}: Invalid weekly activity status.");

            if (WeeklyActivityRules.IsConducted(item.WeeklyStatus))
            {
                if (string.IsNullOrWhiteSpace(item.ActivityTitle))
                    throw new InvalidOperationException($"{item.Label}: Activity title is required.");
            }
            else if (item.RawScore.HasValue ||
                     item.RubricScores?.Any(s => s.HasValue) == true ||
                     item.SubmittedAtUtc.HasValue)
            {
                throw new InvalidOperationException(
                    $"{item.Label}: A stored score belongs to an unrecorded or excluded week. Audited review is required.");
            }
        }

        private static AssessmentScore ApplyApprovedAssessmentRules(
            AssessmentScore item, ComponentGradingRule rule)
        {
            if (rule.EntryMode == AssessmentEntryMode.Direct &&
                !rule.LateSubmission.IsEnabled)
            {
                if (item.RubricScores?.Any(s => s.HasValue) == true)
                    throw new InvalidOperationException($"{item.Label}: Direct score entry cannot consume rubric scores.");
                return item;
            }

            // Untouched placeholders must not require a confirmed maximum or
            // deadline. A documented submission can nevertheless be forfeited.
            if (!item.RawScore.HasValue &&
                item.RubricScores?.Any(s => s.HasValue) != true &&
                !(rule.LateSubmission.IsEnabled && item.SubmittedAtUtc.HasValue))
                return item;

            var computed = AssessmentScoringRules.Calculate(rule, item.MaxScore,
                item.RawScore, item.RubricScores, item.EffectiveDeadlineUtc,
                item.SubmittedAtUtc);

            return item with { RawScore = computed?.FinalRawScore };
        }

        private static void ValidateScore(AssessmentScore item)
        {
            if (item.MaxScore < 0m)
                throw new InvalidOperationException(
                    $"{item.Label}: Maximum score cannot be negative.");

            if (!item.RawScore.HasValue)
                return;

            if (item.MaxScore <= 0m)
                throw new InvalidOperationException(
                    $"{item.Label}: Maximum score must be greater than zero.");

            if (item.RawScore.Value < 0m ||
                item.RawScore.Value > item.MaxScore)
            {
                throw new InvalidOperationException(
                    $"{item.Label}: Score must be between 0 and {item.MaxScore}.");
            }
        }

        private static (decimal? Ratio, bool Complete) ComputePoints(
            IReadOnlyList<AssessmentScore> items)
        {
            var scored = items.Where(i => i.RawScore.HasValue).ToList();
            decimal possible = scored.Sum(i => i.MaxScore);

            if (possible <= 0m)
                return (null, false);

            decimal earned = scored.Sum(i => i.RawScore!.Value);

            bool complete = items.Count > 0 && scored.Count == items.Count;
            return (earned / possible, complete);
        }

        private static (decimal? Ratio, bool Complete) ComputeWeightedExams(
            IReadOnlyList<AssessmentScore> items,
            ComponentGradingRule rule)
        {
            if (items.Any(i => !Periods.Contains(i.Period)))
                throw new InvalidOperationException(
                    "Each weighted examination must have an assessment period.");

            decimal weightedRatio = 0m;
            decimal assessedWeight = 0m;
            bool complete = true;

            foreach (var period in Periods)
            {
                decimal weight = period switch
                {
                    AssessmentPeriod.Prelim => rule.PrelimWeightPercent,
                    AssessmentPeriod.Midterm => rule.MidtermWeightPercent,
                    AssessmentPeriod.Finals => rule.FinalsWeightPercent,
                    _ => 0m
                };

                if (weight == 0m)
                    continue;

                var periodItems = items
                    .Where(i => i.Period == period)
                    .ToList();

                var result = ComputePoints(periodItems);

                if (!result.Complete)
                    complete = false;

                if (result.Ratio.HasValue)
                {
                    weightedRatio += result.Ratio.Value * weight;
                    assessedWeight += weight;
                }
            }

            if (assessedWeight <= 0m)
                return (null, false);

            return (weightedRatio / assessedWeight, complete);
        }

        private static (decimal? Ratio, bool Complete) ComputeQuizzes(
            IReadOnlyList<AssessmentScore> items)
        {
            if (items.Any(i => !Periods.Contains(i.Period) ||
                               (i.Kind != QuizKind.Short &&
                                i.Kind != QuizKind.Long &&
                                i.Kind != QuizKind.Consideration)))
            {
                throw new InvalidOperationException(
                    "Replacement quizzes require a period and quiz kind.");
            }

            if (items.GroupBy(i => new { i.Period, i.Kind })
                .Any(g => g.Count() > 1))
            {
                throw new InvalidOperationException(
                    "Only one short, long and consideration quiz " +
                    "per period is supported in replacement mode.");
            }

            decimal earned = 0m;
            decimal possible = 0m;
            bool complete = true;

            foreach (var period in Periods)
            {
                var shortQuiz = items.FirstOrDefault(i =>
                    i.Period == period && i.Kind == QuizKind.Short);

                var longQuiz = items.FirstOrDefault(i =>
                    i.Period == period && i.Kind == QuizKind.Long);

                var consideration = items.FirstOrDefault(i =>
                    i.Period == period && i.Kind == QuizKind.Consideration);

                var slots = new List<(decimal Ratio, decimal MaxScore)>();

                if (shortQuiz?.RawScore is decimal shortScore)
                    slots.Add((shortScore / shortQuiz.MaxScore, shortQuiz.MaxScore));
                else
                    complete = false;

                if (longQuiz?.RawScore is decimal longScore)
                    slots.Add((longScore / longQuiz.MaxScore, longQuiz.MaxScore));
                else
                    complete = false;

                if (consideration?.RawScore is decimal considerationScore)
                {
                    decimal ratio = considerationScore / consideration.MaxScore;

                    if (slots.Count > 0)
                    {
                        int lowest = slots.Count == 2 &&
                                     slots[1].Ratio < slots[0].Ratio ? 1 : 0;

                        if (ratio > slots[lowest].Ratio)
                            slots[lowest] = (ratio, slots[lowest].MaxScore);
                    }
                    else
                    {
                        // Preserve the old provisional consideration-only rule.
                        slots.Add((ratio, consideration.MaxScore));
                    }
                }

                foreach (var slot in slots)
                {
                    earned += slot.Ratio * slot.MaxScore;
                    possible += slot.MaxScore;
                }
            }

            if (possible <= 0m)
                return (null, false);

            return (earned / possible, complete);
        }
    }
}
