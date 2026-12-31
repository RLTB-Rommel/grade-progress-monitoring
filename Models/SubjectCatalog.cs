using System.ComponentModel.DataAnnotations;
using GradeProgressMonitoring.Data;

namespace GradeProgressMonitoring.Models
{
    public class SubjectCatalog
    {
        public int SubjectCatalogId { get; set; }


        // Curriculum affiliation

        public int? CurriculumVersionId { get; set; }

        public CurriculumVersion? CurriculumVersion { get; set; }


        // Previous subject revision

        public int? PreviousSubjectVersionId { get; set; }

        public SubjectCatalog? PreviousSubjectVersion { get; set; }


        // Subject information

        [Required, MaxLength(30)]
        public string SubjectCode { get; set; } = "";

        [MaxLength(30)]
        public string NormalizedSubjectCode { get; set; } = "";

        [Required, MaxLength(200)]
        public string SubjectTitle { get; set; } = "";

        [Range(0, 30)]
        public decimal Units { get; set; } = 0m;


        // Legacy fields for Version 1 compatibility

        public int? DepartmentId { get; set; }

        public Department? Department { get; set; }

        [MaxLength(80)]
        public string? Program { get; set; }


        // Curriculum placement

        [MaxLength(20)]
        public string? YearLevel { get; set; }

        [MaxLength(20)]
        public string? Semester { get; set; }


        // Teacher submission information

        public string? SubmittedByUserId { get; set; }

        public ApplicationUser? SubmittedByUser { get; set; }

        public DateTime? SubmittedAtUtc { get; set; }

        [MaxLength(2000)]
        public string? TeacherRemarks { get; set; }

        [MaxLength(1000)]
        public string? SupportingReference { get; set; }


        // Administrator review information

        public string? ReviewedByUserId { get; set; }

        public ApplicationUser? ReviewedByUser { get; set; }

        public DateTime? ReviewedAtUtc { get; set; }

        [MaxLength(2000)]
        public string? AdminRemarks { get; set; }


        // Approval status

        public SubjectApprovalStatus ApprovalStatus { get; set; }
            = SubjectApprovalStatus.Pending;


        // Subject availability

        public bool IsActive { get; set; } = true;
    }


    public enum SubjectApprovalStatus
    {
        Pending = 0,
        Approved = 1,
        Returned = 2,
        Rejected = 3,
        LegacyUnverified = 4
    }
}