using System;

namespace GradeProgressMonitoring.Models
{
    /// <summary>
    /// Immutable first-entry evidence, attached to an enrollment rather than an
    /// account. Corrections will be a separate, audited workflow.
    /// </summary>
    public sealed class AssessmentScoreRecord
    {
        public int Id { get; set; }
        public int ClassOfferingId { get; set; }
        public int EnrollmentId { get; set; }
        public int ComponentItemId { get; set; }
        public int GradingConfigurationRevisionId { get; set; }

        public decimal MaximumScore { get; set; }
        public decimal? DirectScore { get; set; }
        public string? RubricScoresJson { get; set; }
        public DateTime? EffectiveDeadlineUtc { get; set; }
        public DateTime? SubmittedAtUtc { get; set; }

        // Store the calculation result as evidence, and verify it on display.
        public decimal? EarnedPoints { get; set; }
        public int DaysLate { get; set; }
        public decimal DeductionPoints { get; set; }
        public bool Forfeited { get; set; }
        public decimal FinalRawScore { get; set; }

        public string EncodedByUserId { get; set; } = "";
        public DateTime EncodedAtUtc { get; set; }
    }
}