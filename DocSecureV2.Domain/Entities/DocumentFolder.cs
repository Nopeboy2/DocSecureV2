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
        public string Name { get; set; } = string.Empty;

        [MaxLength(50)]
        public string Code { get; set; } = string.Empty; // Mã kho (tự sinh từ tên)

        [MaxLength(500)]
        public string? Description { get; set; }

        // --- CÁC TRƯỜNG LIÊN KẾT (QUAN TRỌNG) ---

        // Người tạo kho (Để biết ai là chủ sở hữu)
        public Guid CreatedBy { get; set; }
        [ForeignKey("CreatedBy")]
        public User? Creator { get; set; }

        // Kho thuộc phòng ban nào (Để phân loại hiển thị)
        public int DepartmentId { get; set; }
        [ForeignKey("DepartmentId")]
        public Department? Department { get; set; }

        // -------------------------------------------

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow.AddHours(7);
    }
}