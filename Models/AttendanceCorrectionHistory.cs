using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using GradeProgressMonitoring.Data;

namespace GradeProgressMonitoring.Models
{
    public class AttendanceCorrectionHistory : IValidatableObject
    {
        public int Id { get; set; }


        // The original attendance record remains in the system.

        public int AttendanceRecordId { get; set; }

        public AttendanceRecord AttendanceRecord { get; set; } = null!;


        // Attendance status before and after correction

        [EnumDataType(typeof(AttendanceStatus))]
        public AttendanceStatus PreviousStatus { get; set; }

        [EnumDataType(typeof(AttendanceStatus))]
        public AttendanceStatus NewStatus { get; set; }


        // Remarks before and after correction

        [MaxLength(1000)]
        public string? PreviousRemarks { get; set; }

        [MaxLength(1000)]
        public string? NewRemarks { get; set; }


        // Justification for every correction or reset

        [Required, MaxLength(2000)]
        public string ChangeReason { get; set; } = string.Empty;


        // Actual user who made the correction

        [Required]
        public string ChangedByUserId { get; set; } = string.Empty;

        public ApplicationUser ChangedByUser { get; set; } = null!;

        public DateTime ChangedAtUtc { get; set; } = DateTime.UtcNow;


        // Validation

        public IEnumerable<ValidationResult> Validate(
            ValidationContext validationContext)
        {
            bool unchanged =
                PreviousStatus == NewStatus &&
                string.Equals(
                    PreviousRemarks?.Trim() ?? string.Empty,
                    NewRemarks?.Trim() ?? string.Empty,
                    StringComparison.Ordinal);

            if (unchanged)
                yield return new ValidationResult(
                    "There is no attendance change to record.",
                    new[] { nameof(NewStatus), nameof(NewRemarks) });

            if (string.IsNullOrWhiteSpace(ChangeReason))
                yield return new ValidationResult(
                    "A reason is required for every attendance correction.",
                    new[] { nameof(ChangeReason) });
        }
    }
}