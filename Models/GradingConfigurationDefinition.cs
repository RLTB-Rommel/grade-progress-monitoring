using System;
using System.Collections.Generic;

namespace GradeProgressMonitoring.Models
{
    public enum GradeCalculationMode
    {
        TotalPoints = 0,
        WeightedExamPeriods = 1,
        QuizReplacement = 2
    }

    public enum AssessmentEntryMode
    {
        Direct = 0,
        Rubric = 1
    }

    // Value objects in the immutable approved JSON snapshot, not EF tables.
    public sealed class AssessmentRubricCriterion
    {
        public string Name { get; set; } = "";
        public decimal MaximumPoints { get; set; }
    }

    public sealed class LateDeductionDay
    {
        public decimal DeductionPercent { get; set; }
    }

    public sealed class LateSubmissionPolicy
    {
        public bool IsEnabled { get; set; } = false;

        // Day 1, day 2, ..., final allowable late day. The next day is
        // automatic forfeiture. Percentages are of the assessment maximum.
        public List<LateDeductionDay> Days { get; set; } = new()
        {
            new() { DeductionPercent = 10m },
            new() { DeductionPercent = 20m },
            new() { DeductionPercent = 25m }
        };
    }

    public sealed record AssessmentDeadlineRecord(
        DateTimeOffset DeadlineUtc,
        DateTimeOffset RecordedAtUtc,
        string RecordedByUserId,
        int RevisionId,
        string Reason);

    public sealed class GradingConfigurationDefinition
    {
        public int SchemaVersion { get; set; } = 2;

        public List<ComponentGradingRule> Components { get; set; } = new();

        public List<GradeScaleEntry> GradeScale { get; set; } = new()
        {
            new() { MinimumPercent = 99m, Equivalent = "1.00", IsPassing = true },
            new() { MinimumPercent = 96m, Equivalent = "1.25", IsPassing = true },
            new() { MinimumPercent = 93m, Equivalent = "1.50", IsPassing = true },
            new() { MinimumPercent = 90m, Equivalent = "1.75", IsPassing = true },
            new() { MinimumPercent = 87m, Equivalent = "2.00", IsPassing = true },
            new() { MinimumPercent = 84m, Equivalent = "2.25", IsPassing = true },
            new() { MinimumPercent = 81m, Equivalent = "2.50", IsPassing = true },
            new() { MinimumPercent = 78m, Equivalent = "2.75", IsPassing = true },
            new() { MinimumPercent = 75m, Equivalent = "3.00", IsPassing = true },
            new() { MinimumPercent = 0m, Equivalent = "5.00", IsPassing = false }
        };
    }

    public sealed class ComponentGradingRule
    {
        public ComponentType ComponentType { get; set; }

        public bool IsEnabled { get; set; } = true;

        // Contribution to the overall grade
        public decimal WeightPercent { get; set; }

        // P = (S / T) * Multiplier + Base
        public decimal Multiplier { get; set; } = 100m;
        public decimal Base { get; set; } = 0m;

        // Approved method and reusable rubric for this component.
        // Older revision JSON defaults to direct entry and no late penalty.
        public AssessmentEntryMode EntryMode { get; set; } = AssessmentEntryMode.Direct;

        public List<AssessmentRubricCriterion> RubricCriteria { get; set; } = new();

        public LateSubmissionPolicy LateSubmission { get; set; } = new();

        // Internal aggregation of assessment results
        public GradeCalculationMode CalculationMode { get; set; }
            = GradeCalculationMode.TotalPoints;

        // Used only for WeightedExamPeriods
        public decimal PrelimWeightPercent { get; set; } = 25m;
        public decimal MidtermWeightPercent { get; set; } = 25m;
        public decimal FinalsWeightPercent { get; set; } = 50m;
    }

    public sealed class GradeScaleEntry
    {
        public decimal MinimumPercent { get; set; }

        // String supports numerical and letter-grade scales
        public string Equivalent { get; set; } = "";

        public bool IsPassing { get; set; }
    }
}
