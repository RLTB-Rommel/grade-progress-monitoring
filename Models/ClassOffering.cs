using System.ComponentModel.DataAnnotations;

namespace GradeProgressMonitoring.Models
{
    public class ClassOffering
    {
        public int ClassOfferingId { get; set; }

        // Teacher ownership

        public int? TeacherProfileId { get; set; }
        public TeacherProfile? TeacherProfile { get; set; }

        // Approved subject and curriculum relationship

        public int? SubjectCatalogId { get; set; }
        public SubjectCatalog? SubjectCatalog { get; set; }

        // Historical subject information

        [Required]
        public string SubjectCode { get; set; } = "";

        [Required]
        public string SubjectTitle { get; set; } = "";

        public decimal Units { get; set; }

        // Class information

        [Required]
        public string CourseYearSection { get; set; } = "";

        public ClassType ClassType { get; set; }

        [Required]
        public string Term { get; set; } = "";

        [Required]
        public string SchoolYear { get; set; } = "";

        public string? Days { get; set; }
        public string? Time { get; set; }

        // Grading components

        public ICollection<GradingComponent> Components { get; set; }
            = new List<GradingComponent>();
    }
}