using System;
using System.ComponentModel.DataAnnotations;
using GradeProgressMonitoring.Data;

namespace GradeProgressMonitoring.Models
{
    public enum AttendanceStatus
    {
        NotRecorded = 0,
        Present = 1,
        Late = 2,
        Absent = 3,
        ExcusedAbsence = 4
    }

    public class AttendanceRecord
    {
        public int Id { get; set; }


        // The meeting and enrollment must belong
        // to this same offering.

        public int ClassOfferingId { get; set; }


        // Specific class meeting

        public int AttendanceMeetingId { get; set; }

        public AttendanceMeeting AttendanceMeeting { get; set; } = null!;


        // Student's enrollment in the class,
        // even if not yet account-linked

        public int EnrollmentId { get; set; }

        public Enrollment Enrollment { get; set; } = null!;


        // Attendance status
        // Unrecorded is not the same as absent.

        [EnumDataType(typeof(AttendanceStatus))]
        public AttendanceStatus Status { get; set; }
            = AttendanceStatus.NotRecorded;

        [MaxLength(1000)]
        public string? Remarks { get; set; }


        // Original encoding information

        [Required]
        public string RecordedByUserId { get; set; } = string.Empty;

        public ApplicationUser RecordedByUser { get; set; } = null!;

        public DateTime RecordedAtUtc { get; set; } = DateTime.UtcNow;


        // Last modification information

        public string? UpdatedByUserId { get; set; }

        public ApplicationUser? UpdatedByUser { get; set; }

        public DateTime? UpdatedAtUtc { get; set; }
    }
}