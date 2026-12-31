using System.ComponentModel.DataAnnotations;
using GradeProgressMonitoring.Data;

namespace GradeProgressMonitoring.Models
{
    public class GradingConfigurationRevision
    {
        public int Id { get; set; }


        // ==================================================
        // CLASS OFFERING RELATIONSHIP
        // ==================================================

        public int ClassOfferingId { get; set; }

        public ClassOffering ClassOffering { get; set; } = null!;


        // ==================================================
        // DEPARTMENT AFFILIATION
        // ==================================================

        public int DepartmentId { get; set; }

        public Department Department { get; set; } = null!;


        // ==================================================
        // REVISION INFORMATION
        // ==================================================

        public int RevisionNumber { get; set; }

        public int? PreviousRevisionId { get; set; }

        public GradingConfigurationRevision? PreviousRevision
        {
            get;
            set;
        }


        // ==================================================
        // GRADING CONFIGURATION SNAPSHOT
        // ==================================================

        [Required]
        public string ConfigurationJson { get; set; } = "[]";

        public bool OpenAllItemsForEncoding { get; set; } = false;


        // ==================================================
        // REVISION STATUS
        // ==================================================

        public GradingConfigurationStatus Status { get; set; }
            = GradingConfigurationStatus.Draft;


        // ==================================================
        // CHANGE JUSTIFICATION
        // ==================================================

        [MaxLength(4000)]
        public string? ChangeJustification { get; set; }


        // ==================================================
        // CREATOR INFORMATION
        // ==================================================

        [Required]
        public string CreatedByUserId { get; set; } = string.Empty;

        public ApplicationUser CreatedByUser { get; set; } = null!;

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public DateTime? UpdatedAtUtc { get; set; }


        // ==================================================
        // TEACHER SUBMISSION INFORMATION
        // ==================================================

        public string? SubmittedByUserId { get; set; }

        public ApplicationUser? SubmittedByUser { get; set; }

        public DateTime? SubmittedAtUtc { get; set; }


        // ==================================================
        // DEPARTMENT HEAD REVIEW
        // ==================================================

        public string? ReviewedByUserId { get; set; }

        public ApplicationUser? ReviewedByUser { get; set; }

        public DateTime? ReviewedAtUtc { get; set; }

        [MaxLength(4000)]
        public string? ReviewRemarks { get; set; }


        // ==================================================
        // SHARED RESPONSIBILITY ACKNOWLEDGEMENT
        // ==================================================

        public bool ResponsibilityAcknowledged { get; set; }

        [MaxLength(2000)]
        public string? ResponsibilityStatement { get; set; }


        // ==================================================
        // PRESENTATION TO STUDENTS
        // ==================================================

        public string? PresentedByUserId { get; set; }

        public ApplicationUser? PresentedByUser { get; set; }

        public DateTime? PresentedAtUtc { get; set; }

        public DateTime? PresentationRecordedAtUtc { get; set; }

        [MaxLength(2000)]
        public string? PresentationRemarks { get; set; }


        // ==================================================
        // ACTIVATION AND LOCKING
        // ==================================================

        public DateTime? ActivatedAtUtc { get; set; }

        public DateTime? LockedAtUtc { get; set; }

        public DateTime? SupersededAtUtc { get; set; }
    }


    // ==================================================
    // GRADING CONFIGURATION STATUS
    // ==================================================

    public enum GradingConfigurationStatus
    {
        Draft = 0,

        PendingApproval = 1,

        Returned = 2,

        Rejected = 3,

        Approved = 4,

        Locked = 5,

        Superseded = 6
    }
}