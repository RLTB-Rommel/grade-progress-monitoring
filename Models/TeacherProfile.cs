using System.ComponentModel.DataAnnotations;
using GradeProgressMonitoring.Data;

namespace GradeProgressMonitoring.Models
{
    public class TeacherProfile
    {
        public int Id { get; set; }

        // Teacher information
        [Required]
        [MaxLength(200)]
        public string FullName { get; set; } = string.Empty;

        // Link to Identity account
        [Required]
        public string UserId { get; set; } = string.Empty;

        public ApplicationUser User { get; set; } = null!;

        // Institutional affiliation
        public int DepartmentId { get; set; }

        public Department Department { get; set; } = null!;

        // Administrator approval
        public TeacherApprovalStatus ApprovalStatus { get; set; }
            = TeacherApprovalStatus.Pending;

        // Registration date
        public DateTime RegisteredAtUtc { get; set; }
            = DateTime.UtcNow;

        // Approval date
        public DateTime? ApprovedAtUtc { get; set; }
    }

    public enum TeacherApprovalStatus
    {
        Pending = 0,
        Approved = 1,
        Rejected = 2,
        Suspended = 3
    }
}