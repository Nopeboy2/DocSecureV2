using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DocSecureV2.Domain.Entities
{
    [Table("DocumentFolders")]
    public class DocumentFolder
    {
        [Key]
        public int Id { get; set; }

        [Required]
        [MaxLength(100)]
        public string Name { get; set; } = string.Empty; // Tên kho

        [MaxLength(20)]
        public string? Code { get; set; } // Mã kho (VD: IT_DOCS)

        [MaxLength(500)]
        public string? Description { get; set; } // Mô tả kho

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}