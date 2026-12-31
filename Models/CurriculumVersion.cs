using System.ComponentModel.DataAnnotations;

namespace GradeProgressMonitoring.Models
{
    public class CurriculumVersion
    {
        public int Id { get; set; }


        // Academic program relationship

        public int AcademicProgramId { get; set; }

        public AcademicProgram AcademicProgram { get; set; } = null!;


        // Official curriculum identification

        [Required]
        [MaxLength(40)]
        public string Code { get; set; } = string.Empty;

        [Required]
        [MaxLength(150)]
        public string Name { get; set; } = string.Empty;


        // Initial implementation year

        [MaxLength(20)]
        public string? EffectiveSchoolYear { get; set; }


        // Additional curriculum information

        [MaxLength(1000)]
        public string? Remarks { get; set; }


        // Curriculum availability

        public bool IsActive { get; set; } = true;
    }
}