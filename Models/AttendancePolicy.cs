using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using GradeProgressMonitoring.Data;

namespace GradeProgressMonitoring.Models
{
    public enum AttendanceCountingBasis
    {
        ClassMeetings = 1,
        ContactHours = 2
    }

    public enum AttendanceCountingMethod
    {
        Accumulated = 0,
        Consecutive = 1
    }

    public enum AttendanceThresholdUnit
    {
        Count = 1,
        PercentageOfScheduled = 2
    }

    public enum ExcusedAbsenceTreatment
    {
        Exclude = 1,
        CountAsAbsence = 2
    }

    public class AttendancePolicy : IValidatableObject
    {
        public int Id { get; set; }

        // Official institutional policy and version
        [Required, MaxLength(150)]
        public string Name { get; set; } = string.Empty;

        [Required, MaxLength(1000)]
        public string PolicyReference { get; set; } = string.Empty;

        [Required, MaxLength(40)]
        public string Version { get; set; } = string.Empty;

        // Absence counting and warning thresholds
        public AttendanceCountingBasis CountingBasis { get; set; }
        public AttendanceCountingMethod CountingMethod { get; set; }
            = AttendanceCountingMethod.Accumulated;

        public AttendanceThresholdUnit ThresholdUnit { get; set; }

        [Range(typeof(decimal), "0.01", "100000")]
        public decimal AbsenceWarningThreshold { get; set; }

        [Range(typeof(decimal), "0.01", "100000")]
        public decimal AbsenceDropReviewThreshold { get; set; }

        // False: at or above threshold. True: strictly above threshold.
        public bool DropReviewWhenExceeded { get; set; }

        // Optional conversion of accumulated late arrivals into absences.
        // Both values must be null when conversion is not applicable.
        [Range(1, 10000)]
        public int? LateArrivalsPerAbsence { get; set; }

        [Range(typeof(decimal), "0.01", "100000")]
        public decimal? AbsenceUnitsPerLateGroup { get; set; }

        // Optional independent late-arrival thresholds (counts).
        [Range(1, 10000)]
        public int? LateWarningThreshold { get; set; }

        [Range(1, 10000)]
        public int? LateDropReviewThreshold { get; set; }

        // Explicitly select the official treatment of excused absences.
        public ExcusedAbsenceTreatment ExcusedAbsences { get; set; }

        // Creation and publication history. A new policy version should
        // be created instead of modifying an already published policy.
        [Required]
        public string CreatedByUserId { get; set; } = string.Empty;
        public ApplicationUser CreatedByUser { get; set; } = null!;
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public string? PublishedByUserId { get; set; }
        public ApplicationUser? PublishedByUser { get; set; }
        public DateTime? PublishedAtUtc { get; set; }

        public string? RetiredByUserId { get; set; }
        public ApplicationUser? RetiredByUser { get; set; }
        public DateTime? RetiredAtUtc { get; set; }

        public IEnumerable<ValidationResult> Validate(
            ValidationContext validationContext)
        {
            if (!Enum.IsDefined(CountingBasis))
                yield return new ValidationResult(
                    "Select the attendance counting basis.",
                    new[] { nameof(CountingBasis) });

            if (!Enum.IsDefined(CountingMethod))
                yield return new ValidationResult(
                    "Select a valid absence counting method.", new[] { nameof(CountingMethod) });

            if (CountingMethod == AttendanceCountingMethod.Consecutive &&
                (CountingBasis != AttendanceCountingBasis.ClassMeetings ||
                 ThresholdUnit != AttendanceThresholdUnit.Count))
                yield return new ValidationResult(
                    "Consecutive absence rules require class meetings and absolute count.",
                    new[] { nameof(CountingMethod), nameof(CountingBasis), nameof(ThresholdUnit) });

            if (!Enum.IsDefined(ThresholdUnit))
                yield return new ValidationResult(
                    "Select the threshold unit.",
                    new[] { nameof(ThresholdUnit) });

            if (!Enum.IsDefined(ExcusedAbsences))
                yield return new ValidationResult(
                    "Select how excused absences are counted.",
                    new[] { nameof(ExcusedAbsences) });

            if (AbsenceDropReviewThreshold <= AbsenceWarningThreshold)
                yield return new ValidationResult(
                    "The drop-review threshold must be greater than the warning threshold.",
                    new[] { nameof(AbsenceDropReviewThreshold) });

            if (ThresholdUnit == AttendanceThresholdUnit.PercentageOfScheduled
                && (AbsenceWarningThreshold > 100m || AbsenceDropReviewThreshold > 100m))
                yield return new ValidationResult(
                    "Percentage thresholds cannot exceed 100%.",
                    new[] { nameof(AbsenceWarningThreshold), nameof(AbsenceDropReviewThreshold) });

            if (CountingBasis == AttendanceCountingBasis.ClassMeetings
                && ThresholdUnit == AttendanceThresholdUnit.Count
                && (decimal.Truncate(AbsenceWarningThreshold) != AbsenceWarningThreshold
                    || decimal.Truncate(AbsenceDropReviewThreshold) != AbsenceDropReviewThreshold))
                yield return new ValidationResult(
                    "Meeting-count thresholds must be whole numbers.",
                    new[] { nameof(AbsenceWarningThreshold), nameof(AbsenceDropReviewThreshold) });

            if (LateArrivalsPerAbsence.HasValue != AbsenceUnitsPerLateGroup.HasValue)
                yield return new ValidationResult(
                    "Specify both late-conversion values or leave both blank.",
                    new[] { nameof(LateArrivalsPerAbsence), nameof(AbsenceUnitsPerLateGroup) });

            if (CountingBasis == AttendanceCountingBasis.ClassMeetings
                && AbsenceUnitsPerLateGroup is decimal units
                && decimal.Truncate(units) != units)
                yield return new ValidationResult(
                    "Converted absence meetings must be a whole number.",
                    new[] { nameof(AbsenceUnitsPerLateGroup) });

            if (LateWarningThreshold is int lateWarning
                && LateDropReviewThreshold is int lateDrop
                && lateDrop <= lateWarning)
                yield return new ValidationResult(
                    "The late drop-review threshold must be greater than the late warning threshold.",
                    new[] { nameof(LateDropReviewThreshold) });
        }
    }

    // Append-only history of explicitly authorized class policy revisions.
    public sealed class ClassAttendancePolicyChange
    {
        public int Id { get; set; }
        public int ClassOfferingId { get; set; }
        public int PreviousPolicyId { get; set; }
        public AttendancePolicy PreviousPolicy { get; set; } = null!;
        public int NewPolicyId { get; set; }
        public AttendancePolicy NewPolicy { get; set; } = null!;

        [Required]
        public string PreviousAssignedByUserId { get; set; } = string.Empty;
        public ApplicationUser PreviousAssignedByUser { get; set; } = null!;
        public DateTime PreviousAssignedAtUtc { get; set; }

        [Required]
        public string ChangedByUserId { get; set; } = string.Empty;
        public ApplicationUser ChangedByUser { get; set; } = null!;
        public DateTime ChangedAtUtc { get; set; }
        [Required, MaxLength(1000)]
        public string Reason { get; set; } = string.Empty;
    }

}