using System;
using System.ComponentModel.DataAnnotations;

namespace GradeProgressMonitoring.Models;

public sealed class FacultyDevelopmentPlan
{
    public int Id { get; set; }
    public int TeacherProfileId { get; set; }
    public DateOnly PeriodStart { get; set; }
    public int Revision { get; set; }
    [Required] public string DataJson { get; set; } = "";
    public DateTime UpdatedAtUtc { get; set; }
}

public sealed class FacultyTrainingProvider
{
    public int Id { get; set; }
    [Required, MaxLength(200)] public string Name { get; set; } = "";
    [Required, MaxLength(800)] public string Website { get; set; } = "";
    [MaxLength(500)] public string Specializations { get; set; } = "";
    public bool IsActive { get; set; }
    public int? SuggestedByTeacherProfileId { get; set; }
    public int Revision { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}

public sealed class FacultyTrainingOpportunity
{
    public int Id { get; set; }
    public int ProviderId { get; set; }
    [Required, MaxLength(250)] public string Title { get; set; } = "";
    [MaxLength(600)] public string Tags { get; set; } = "";
    [Required, MaxLength(40)] public string Delivery { get; set; } = "";
    [MaxLength(250)] public string Location { get; set; } = "";
    [MaxLength(150)] public string CostNote { get; set; } = "";
    [MaxLength(250)] public string CertificateNote { get; set; } = "";
    [MaxLength(250)] public string CpdNote { get; set; } = "";
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public DateOnly? RegistrationDeadline { get; set; }
    [Required, MaxLength(800)] public string SourceUrl { get; set; } = "";
    public bool IsPublished { get; set; }
    public DateOnly? VerifiedOn { get; set; }
    public int Revision { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}
