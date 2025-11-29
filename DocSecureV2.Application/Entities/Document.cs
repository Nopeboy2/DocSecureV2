using System.ComponentModel.DataAnnotations;

namespace DocSecureV2.Domain.Entities
{
    public class Document
    {
        public Guid Id { get; set; }

        [Required]
        [MaxLength(255)]
        public string Title { get; set; } = string.Empty;

        [Required]
        public string MinioObjectName { get; set; } = string.Empty; // Tên file trên Storage

        [Required]
        [MaxLength(20)]
        public string Status { get; set; } = "Draft"; // Draft, Pending, Published

        // Metadata Owner
        public int DepartmentId { get; set; }
        public Department? Department { get; set; }
        public Guid CreatedBy { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}