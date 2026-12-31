using System;
using System.ComponentModel.DataAnnotations;

namespace GradeProgressMonitoring.Models;

// Class-scoped action log. No diagnoses, personal contacts or unrelated details.
public sealed class StudentAcademicConsultation
{
    public int Id { get; set; }
    public int ClassOfferingId { get; set; }
    public int EnrollmentId { get; set; }
    [Required, MaxLength(450)] public string RecordedByUserId { get; set; } = "";
    public DateOnly OccurredOn { get; set; }
    [Required, MaxLength(60)] public string Action { get; set; } = "";
    [MaxLength(500)] public string? FollowUp { get; set; }
    public DateTime RecordedAtUtc { get; set; }
}
