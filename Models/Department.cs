using System.ComponentModel.DataAnnotations;

namespace GradeProgressMonitoring.Models
{
    public class Department
    {
        public int Id { get; set; }

        [Required]
        [MaxLength(20)]
        public string Code { get; set; } = string.Empty;

        [Required]
        [MaxLength(150)]
        public string Name { get; set; } = string.Empty;

        public int CollegeId { get; set; }

        public College College { get; set; } = null!;

        public bool IsActive { get; set; } = true;
    }
}
