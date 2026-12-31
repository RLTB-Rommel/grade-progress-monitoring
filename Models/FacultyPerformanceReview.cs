using System;
using System.ComponentModel.DataAnnotations;

namespace GradeProgressMonitoring.Models;

public sealed class FacultyPerformanceReview
{
    public int Id { get; set; }
    public int TeacherProfileId { get; set; }
    public int ReportingYear { get; set; }
    public int Half { get; set; }
    public int Revision { get; set; }
    [Required] public string DataJson { get; set; } = "";
    public DateTime UpdatedAtUtc { get; set; }
}
