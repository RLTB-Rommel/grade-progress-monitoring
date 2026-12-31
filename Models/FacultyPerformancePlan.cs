using System;
using System.ComponentModel.DataAnnotations;

namespace GradeProgressMonitoring.Models
{
    // Separate from grading, attendance and official evaluation records.
    public sealed class FacultyPerformancePlan
    {
        public int Id { get; set; }
        public int TeacherProfileId { get; set; }
        public int ReportingYear { get; set; }
        public int Half { get; set; } // 1 = January–June; 2 = July–December
        public int Revision { get; set; }
        [Required, MaxLength(60)] public string CatalogVersion { get; set; } = "";
        [Required] public string TargetsJson { get; set; } = "";
        [MaxLength(150)] public string? ProposedRaterName { get; set; }
        [MaxLength(150)] public string? ProposedRaterPosition { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
    }
}
