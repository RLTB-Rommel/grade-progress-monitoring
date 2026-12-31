using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using GradeProgressMonitoring.Data;

namespace GradeProgressMonitoring.Models
{
    public enum AttendanceMeetingStatus
    {
        Scheduled = 0,
        Conducted = 1,
        Cancelled = 2
    }

    public class AttendanceMeeting : IValidatableObject
    {
        public int Id { get; set; }


        // Class offering relationship

        public int ClassOfferingId { get; set; }

        public ClassOffering ClassOffering { get; set; } = null!;


        // Local class date and meeting schedule

        public DateOnly MeetingDate { get; set; }

        public TimeOnly StartTime { get; set; }

        public TimeOnly EndTime { get; set; }

        [NotMapped]
        public int ContactMinutes =>
            (int)(EndTime.ToTimeSpan() -
                StartTime.ToTimeSpan()).TotalMinutes;


        // Planned, conducted or cancelled class meeting

        public AttendanceMeetingStatus Status { get; set; }
            = AttendanceMeetingStatus.Scheduled;

        [MaxLength(1000)]
        public string? Remarks { get; set; }


        // Optional link to the cancelled meeting being replaced

        public int? ReplacesMeetingId { get; set; }

        public AttendanceMeeting? ReplacesMeeting { get; set; }


        // Creation and modification information

        [Required]
        public string CreatedByUserId { get; set; } = string.Empty;

        public ApplicationUser CreatedByUser { get; set; } = null!;

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public string? UpdatedByUserId { get; set; }

        public ApplicationUser? UpdatedByUser { get; set; }

        public DateTime? UpdatedAtUtc { get; set; }


        // Confirmation that the class meeting was conducted

        public string? ConductedByUserId { get; set; }

        public ApplicationUser? ConductedByUser { get; set; }

        public DateTime? ConductedAtUtc { get; set; }


        // Cancellation information

        public string? CancelledByUserId { get; set; }

        public ApplicationUser? CancelledByUser { get; set; }

        public DateTime? CancelledAtUtc { get; set; }

        [MaxLength(1000)]
        public string? CancellationReason { get; set; }


        // Student attendance records

        public ICollection<AttendanceRecord> AttendanceRecords { get; set; }
            = new List<AttendanceRecord>();


        // Validation

        public IEnumerable<ValidationResult> Validate(
            ValidationContext validationContext)
        {
            if (MeetingDate == default)
                yield return new ValidationResult(
                    "Select a class meeting date.",
                    new[] { nameof(MeetingDate) });

            if (EndTime <= StartTime)
                yield return new ValidationResult(
                    "End time must be later than start time.",
                    new[] { nameof(EndTime) });

            if (StartTime.Ticks % TimeSpan.TicksPerMinute != 0
                || EndTime.Ticks % TimeSpan.TicksPerMinute != 0)
                yield return new ValidationResult(
                    "Class times must be entered in whole minutes.",
                    new[] { nameof(StartTime), nameof(EndTime) });

            if (!Enum.IsDefined(Status))
                yield return new ValidationResult(
                    "Select a valid meeting status.",
                    new[] { nameof(Status) });

            if (Status == AttendanceMeetingStatus.Cancelled
                && string.IsNullOrWhiteSpace(CancellationReason))
                yield return new ValidationResult(
                    "Enter the reason for cancellation.",
                    new[] { nameof(CancellationReason) });
        }
    }
}