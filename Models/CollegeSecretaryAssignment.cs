using System;
using System.ComponentModel.DataAnnotations;
using GradeProgressMonitoring.Data;

namespace GradeProgressMonitoring.Models
{
    public class CollegeSecretaryAssignment
    {
        public int Id { get; set; }


        // College under the secretary's authority

        public int CollegeId { get; set; }

        public College College { get; set; } = null!;


        // College Secretary's Identity account

        [Required]
        public string UserId { get; set; } = string.Empty;

        public ApplicationUser User { get; set; } = null!;


        // Administrator who designated the College Secretary

        [Required]
        public string AssignedByUserId { get; set; } = string.Empty;

        public ApplicationUser AssignedByUser { get; set; } = null!;

        public DateTime AssignedAtUtc { get; set; } = DateTime.UtcNow;


        // End of designation
        // Null means the designation is still active

        public DateTime? EndedAtUtc { get; set; }

        public string? EndedByUserId { get; set; }

        public ApplicationUser? EndedByUser { get; set; }

        [MaxLength(1000)]
        public string? EndReason { get; set; }
    }
}