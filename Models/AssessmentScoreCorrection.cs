using System;

namespace GradeProgressMonitoring.Models
{
    // Append-only corrected score snapshot. The original score record and
    // every earlier correction remain unchanged for accountability.
    public sealed class AssessmentScoreCorrection
    {
        public int Id { get; set; }
        public int AssessmentScoreRecordId { get; set; }
        public int CorrectionNumber { get; set; }

        public decimal? DirectScore { get; set; }
        public string? RubricScoresJson { get; set; }
        public DateTime? SubmittedAtUtc { get; set; }

        public decimal? EarnedPoints { get; set; }
        public int DaysLate { get; set; }
        public decimal DeductionPoints { get; set; }
        public bool Forfeited { get; set; }
        public decimal FinalRawScore { get; set; }

        public string CorrectedByUserId { get; set; } = "";
        public DateTime CorrectedAtUtc { get; set; }
    }
}
