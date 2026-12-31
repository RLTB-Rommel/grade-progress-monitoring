using System.ComponentModel.DataAnnotations;

namespace GradeProgressMonitoring.Models;

public sealed class StudentAcademicProfileException(string message) : Exception(message) { }

// Student-entered advising information. This is NOT an official registrar record.
public sealed class StudentAcademicProfileInput
{
    [Required(ErrorMessage = "Select your academic program.")]
    public int? ProgramId { get; set; }

    [StringLength(180)]
    public string? OtherProgram { get; set; }

    [Required(ErrorMessage = "Enter the starting school year of your first TUP admission.")]
    [Range(1900, 2100)]
    public int? FirstAdmissionYear { get; set; }

    [Required(ErrorMessage = "Select your first admission term.")]
    public string FirstAdmissionTerm { get; set; } = "";

    // Optional: no date is inferred from a student number, school year or term.
    public DateOnly? FirstAdmissionDate { get; set; }

    [Required(ErrorMessage = "Enter the school year your current information refers to.")]
    [Range(1900, 2100)]
    public int? CurrentSchoolYear { get; set; }

    [Required(ErrorMessage = "Select your current term.")]
    public string CurrentTerm { get; set; } = "";

    [Required(ErrorMessage = "Select your year level.")]
    [Range(0, 20)]
    public int? YearLevel { get; set; }

    [Required(ErrorMessage = "Select your enrollment status.")]
    public string EnrollmentStatus { get; set; } = "";

    [Required(ErrorMessage = "Select your admission route.")]
    public string EntryRoute { get; set; } = "";

    [Required(ErrorMessage = "Indicate whether you have shifted programs.")]
    public string ShiftedProgram { get; set; } = "";

    [Required(ErrorMessage = "Indicate whether you have interrupted your studies.")]
    public string InterruptedStudies { get; set; } = "";

    [Range(0, 1000)]
    public int? OutstandingFailedSubjects { get; set; }

    public bool Acknowledged { get; set; }
}

public sealed record StudentAcademicProgramChoice(int Id, string Label, bool IsActive);

public sealed record StudentAcademicProfileSubmission(
    int Revision, int? ProgramId, string ProgramLabel, string? OtherProgram,
    int FirstAdmissionYear, string FirstAdmissionTerm, DateOnly? FirstAdmissionDate,
    int CurrentSchoolYear, string CurrentTerm, int YearLevel,
    string EnrollmentStatus, string EntryRoute, string ShiftedProgram,
    string InterruptedStudies, int? OutstandingFailedSubjects, DateTimeOffset SubmittedAtUtc)
{
    public StudentAcademicProfileInput ToInput() => new()
    {
        ProgramId = ProgramId ?? 0,
        OtherProgram = OtherProgram,
        FirstAdmissionYear = FirstAdmissionYear,
        FirstAdmissionTerm = FirstAdmissionTerm,
        FirstAdmissionDate = FirstAdmissionDate,
        CurrentSchoolYear = CurrentSchoolYear,
        CurrentTerm = CurrentTerm,
        YearLevel = YearLevel,
        EnrollmentStatus = EnrollmentStatus,
        EntryRoute = EntryRoute,
        ShiftedProgram = ShiftedProgram,
        InterruptedStudies = InterruptedStudies,
        OutstandingFailedSubjects = OutstandingFailedSubjects,
        Acknowledged = false
    };
}

public sealed record StudentAcademicProfileIdentity(
    string StudentUserId, string StudentNumber, string RosterName,
    string RosterSections, string RegisteredEmail, int LinkedClassCount);

public sealed record StudentAcademicProfileView(
    StudentAcademicProfileIdentity? Identity,
    StudentAcademicProfileSubmission? Latest,
    IReadOnlyList<StudentAcademicProgramChoice> Programs,
    string? LinkMessage);

public sealed record StudentAcademicProfileAdminView(
    StudentAcademicProfileIdentity Identity,
    IReadOnlyList<StudentAcademicProfileSubmission> History);
