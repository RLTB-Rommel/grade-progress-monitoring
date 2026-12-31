using Microsoft.AspNetCore.Identity;
using GradeProgressMonitoring.Models;

namespace GradeProgressMonitoring.Data;

public class ApplicationUser : IdentityUser
{
    // Existing student profile relationship
    public int? StudentProfileId { get; set; }

    public StudentProfile? StudentProfile { get; set; }

    // New teacher profile relationship
    public TeacherProfile? TeacherProfile { get; set; }
}