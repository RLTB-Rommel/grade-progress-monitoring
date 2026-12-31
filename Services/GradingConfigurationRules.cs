using System;
using System.Collections.Generic;
using System.Linq;
using GradeProgressMonitoring.Models;

namespace GradeProgressMonitoring.Services
{
    public static class GradingConfigurationRules
    {
        public static GradingConfigurationDefinition CreateDefault(
            ClassType classType)
        {
            if (classType != ClassType.Lecture &&
                classType != ClassType.Laboratory)
                throw new ArgumentOutOfRangeException(nameof(classType));

            bool lecture = classType == ClassType.Lecture;
            var configuration = new GradingConfigurationDefinition();

            foreach (var type in Enum.GetValues<ComponentType>())
            {
                decimal weight = type switch
                {
                    ComponentType.Attendance => 10m,
                    ComponentType.Activity => lecture ? 20m : 40m,
                    ComponentType.Recitation => lecture ? 10m : 0m,
                    ComponentType.Quizzes => lecture ? 20m : 10m,
                    ComponentType.MajorOrPractical => 30m,
                    ComponentType.ReportingOrProject => 10m,
                    _ => 0m
                };

                configuration.Components.Add(new ComponentGradingRule
                {
                    ComponentType = type,
                    IsEnabled = weight > 0m,
                    WeightPercent = weight,
                    Multiplier = 100m,
                    Base = 0m,
                    CalculationMode = type switch
                    {
                        ComponentType.Quizzes =>
                            GradeCalculationMode.QuizReplacement,

                        ComponentType.MajorOrPractical when lecture =>
                            GradeCalculationMode.WeightedExamPeriods,

                        _ => GradeCalculationMode.TotalPoints
                    }
                });
            }

            return configuration;
        }

        public static List<string> Validate(
            GradingConfigurationDefinition? configuration)
        {
            var errors = new List<string>();

            if (configuration is null)
            {
                errors.Add("Grading configuration is required.");
                return errors;
            }

            if (configuration.SchemaVersion != 1 && configuration.SchemaVersion != 2)
                errors.Add("Unsupported grading configuration version.");

            var components = configuration.Components;

            if (components is null || components.Any(c => c is null))
            {
                errors.Add("Component rules are missing or invalid.");
            }
            else
            {
                var types = new HashSet<ComponentType>();

                foreach (var rule in components)
                {
                    var name = rule.ComponentType.ToString();

                    if (!Enum.IsDefined(rule.ComponentType) ||
                        !types.Add(rule.ComponentType))
                    {
                        errors.Add($"Invalid or duplicate component: {name}.");
                    }

                    foreach (var scoringError in AssessmentScoringRules.Validate(rule))
                        errors.Add($"{name}: {scoringError}");

                    if (configuration.SchemaVersion == 1 &&
                        (rule.EntryMode != AssessmentEntryMode.Direct ||
                         rule.LateSubmission?.IsEnabled == true))
                        errors.Add($"{name}: Rubric and late policy settings require configuration version 2.");

                    if (rule.IsEnabled)
                    {
                        if (rule.WeightPercent <= 0m ||
                            rule.WeightPercent > 100m ||
                            decimal.Round(rule.WeightPercent, 2) !=
                                rule.WeightPercent)
                        {
                            errors.Add(
                                $"{name}: Weight must be greater than 0 and " +
                                "at most 100, with up to two decimal places.");
                        }

                        if (rule.Multiplier <= 0m ||
                            rule.Multiplier > 100m ||
                            rule.Base < 0m ||
                            rule.Base > 100m ||
                            rule.Multiplier + rule.Base != 100m)
                        {
                            errors.Add(
                                $"{name}: Multiplier must be positive, base " +
                                "must be nonnegative, and their sum must be 100.");
                        }

                        if (!Enum.IsDefined(rule.CalculationMode))
                            errors.Add($"{name}: Invalid calculation mode.");

                        if (rule.CalculationMode ==
                            GradeCalculationMode.WeightedExamPeriods)
                        {
                            if (rule.ComponentType !=
                                ComponentType.MajorOrPractical)
                            {
                                errors.Add(
                                    $"{name}: Exam period weighting is only " +
                                    "available for examinations or practical tests.");
                            }

                            var weights = new[]
                            {
                                rule.PrelimWeightPercent,
                                rule.MidtermWeightPercent,
                                rule.FinalsWeightPercent
                            };

                            if (weights.Any(w => w < 0m || w > 100m) ||
                                weights.Sum() != 100m)
                            {
                                errors.Add(
                                    $"{name}: Exam period weights must be " +
                                    "between 0 and 100 and total 100.");
                            }
                        }

                        if (rule.CalculationMode ==
                            GradeCalculationMode.QuizReplacement &&
                            rule.ComponentType != ComponentType.Quizzes)
                        {
                            errors.Add(
                                $"{name}: Consideration quiz replacement " +
                                "is available only for quizzes.");
                        }
                    }
                    else if (rule.WeightPercent != 0m)
                    {
                        errors.Add($"{name}: Disabled components must have zero weight.");
                    }
                }

                foreach (var type in Enum.GetValues<ComponentType>())
                {
                    if (!types.Contains(type))
                        errors.Add($"Missing component rule: {type}.");
                }

                var enabled = components.Where(c => c.IsEnabled).ToList();

                if (enabled.Count == 0)
                    errors.Add("Enable at least one grading component.");

                // Sum only when each weight is within safe bounds.
                if (enabled.All(c => c.WeightPercent >= 0m &&
                                     c.WeightPercent <= 100m))
                {
                    decimal total = enabled.Sum(c => c.WeightPercent);

                    if (total != 100m)
                        errors.Add($"Enabled component weights must total 100%. Current total: {total}%.");
                }
            }

            var scale = configuration.GradeScale;

            if (scale is null || scale.Count == 0 ||
                scale.Any(s => s is null))
            {
                errors.Add("A valid grade equivalency scale is required.");
            }
            else
            {
                var thresholds = new HashSet<decimal>();

                foreach (var entry in scale)
                {
                    if (entry.MinimumPercent < 0m ||
                        entry.MinimumPercent > 100m)
                    {
                        errors.Add("Grade scale thresholds must be between 0 and 100.");
                    }

                    if (!thresholds.Add(entry.MinimumPercent))
                        errors.Add($"Duplicate grade threshold: {entry.MinimumPercent}%.");

                    if (string.IsNullOrWhiteSpace(entry.Equivalent))
                        errors.Add($"Missing grade equivalent at {entry.MinimumPercent}%.");
                }

                if (!thresholds.Contains(0m))
                    errors.Add("The grade scale must include a 0% minimum threshold.");
            }

            return errors;
        }

        public static void ValidateOrThrow(
            GradingConfigurationDefinition? configuration)
        {
            var errors = Validate(configuration);

            if (errors.Count > 0)
                throw new InvalidOperationException(
                    string.Join(Environment.NewLine, errors));
        }
    }
}
