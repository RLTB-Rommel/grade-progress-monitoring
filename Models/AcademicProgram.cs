using System.ComponentModel.DataAnnotations;

namespace GradeProgressMonitoring.Models
{
    public class AcademicProgram
    {
        public int Id { get; set; }


        // Official program information

        [Required]
        [MaxLength(30)]
        public string Code { get; set; } = string.Empty;

        [Required]
        [MaxLength(200)]
        public string Name { get; set; } = string.Empty;


        // Department affiliation

        public int DepartmentId { get; set; }

        public Department Department { get; set; } = null!;


        // Program status

        public bool IsActive { get; set; } = true;


        // Associated curriculum versions

        public ICollection<CurriculumVersion> CurriculumVersions
        { get; set; } = new List<CurriculumVersion>();
    }
}