using System.ComponentModel.DataAnnotations;

namespace DocSecureV2.Domain.Entities
{
    public class Department
    {
        public int Id { get; set; }

        [Required]
        [MaxLength(100)]
        public string Name { get; set; } = string.Empty;

        [Required]
        [MaxLength(20)]
        public string Code { get; set; } = string.Empty;
        [MaxLength(500)]
        public string Description { get; set; }
    }
}