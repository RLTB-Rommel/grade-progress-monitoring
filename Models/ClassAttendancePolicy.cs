using System;
using System.ComponentModel.DataAnnotations;
using GradeProgressMonitoring.Data;

namespace GradeProgressMonitoring.Models
{
    public class ClassAttendancePolicy
    {
        // One assigned policy version per class offering.

        [Key]
        public int ClassOfferingId { get; set; }

        public ClassOffering ClassOffering { get; set; } = null!;


        // Reference the exact published policy version used by this class.

        public int AttendancePolicyId { get; set; }

        public AttendancePolicy AttendancePolicy { get; set; } = null!;


        // Administrator who assigned the policy

        [Required]
        public string AssignedByUserId { get; set; } = string.Empty;

        public ApplicationUser AssignedByUser { get; set; } = null!;

        public DateTime AssignedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
