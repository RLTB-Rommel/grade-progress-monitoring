using System;
using System.ComponentModel.DataAnnotations;

namespace GradeProgressMonitoring.Models
{
    public enum FacultyMeetingMode { FaceToFace = 1, Online = 2 }

    // Reporting metadata, not attendance evidence. Revisions are append-only.
    public sealed class FacultyMeetingReport
    {
        public int Id { get; set; }
        public int AttendanceMeetingId { get; set; }
        public int ClassOfferingId { get; set; }
        public int Revision { get; set; }
        public FacultyMeetingMode Mode { get; set; }
        [MaxLength(1000)] public string? Accomplishment { get; set; }
        [Required] public string RecordedByUserId { get; set; } = "";
        public DateTime RecordedAtUtc { get; set; }
    }

    public static class FacultyMeetingModeLabels
    {
        public static string Display(FacultyMeetingMode? mode) => mode switch
        {
            FacultyMeetingMode.FaceToFace => "Face-to-face class",
            FacultyMeetingMode.Online => "Online class",
            _ => "Class mode not recorded"
        };
    }
}
