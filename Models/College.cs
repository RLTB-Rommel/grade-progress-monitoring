using System.ComponentModel.DataAnnotations;

namespace GradeProgressMonitoring.Models
{
    public class College
    {
        public int Id { get; set; }

        [Required]
        [MaxLength(20)]
        public string Code { get; set; } = string.Empty;

        [Required]
        [MaxLength(150)]
        public string Name { get; set; } = string.Empty;

        public bool IsActive { get; set; } = true;

        public ICollection<Department> Departments { get; set; }
            = new List<Department>();
    }
}
