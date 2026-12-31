using System;
using System.ComponentModel.DataAnnotations;
using GradeProgressMonitoring.Data;

namespace GradeProgressMonitoring.Models
{
    public class DepartmentHeadAssignment
    {
        public int Id { get; set; }


        // Department under the head's authority.

        public int DepartmentId { get; set; }

        public Department Department { get; set; } = null!;


        // Department head's own Identity account.

        [Required]
        public string UserId { get; set; } = string.Empty;

        public ApplicationUser User { get; set; } = null!;


        // Assignment and appointing administrator.

        [Required]
        public string AssignedByUserId { get; set; } = string.Empty;

        public ApplicationUser AssignedByUser { get; set; } = null!;

        public DateTime AssignedAtUtc { get; set; } = DateTime.UtcNow;


        // Null means the assignment is still active.

        public DateTime? EndedAtUtc { get; set; }

        public string? EndedByUserId { get; set; }

        public ApplicationUser? EndedByUser { get; set; }

        [MaxLength(1000)]
        public string? EndReason { get; set; }
    }
}