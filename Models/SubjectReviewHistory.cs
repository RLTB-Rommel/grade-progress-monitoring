using System.ComponentModel.DataAnnotations;
using GradeProgressMonitoring.Data;

namespace GradeProgressMonitoring.Models
{
    public class SubjectReviewHistory
    {
        public int Id { get; set; }


        // Associated subject version

        public int SubjectCatalogId { get; set; }

        public SubjectCatalog SubjectCatalog { get; set; } = null!;


        // Person responsible for the action

        [Required]
        public string ActorUserId { get; set; } = string.Empty;

        public ApplicationUser ActorUser { get; set; } = null!;


        // Recorded action

        public SubjectReviewAction Action { get; set; }


        // Approval status before and after the action

        public SubjectApprovalStatus? PreviousStatus { get; set; }

        public SubjectApprovalStatus NewStatus { get; set; }


        // Historical remarks

        [MaxLength(2000)]
        public string? Remarks { get; set; }


        // Optional snapshot of subject information

        public string? SubjectSnapshotJson { get; set; }


        // Date and time of action

        public DateTime OccurredAtUtc { get; set; }
            = DateTime.UtcNow;
    }


    public enum SubjectReviewAction
    {
        Submitted = 0,
        Resubmitted = 1,
        Approved = 2,
        Returned = 3,
        Rejected = 4,
        Corrected = 5,
        Archived = 6,
        Reactivated = 7
    }
}