using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DocSecureV2.Domain.Entities
{
    [Table("FolderAuditLogs")]
    public class FolderAuditLog
    {
        [Key]
        public int Id { get; set; }

        public int FolderId { get; set; } // ID kho bị tác động

        [Required]
        [MaxLength(50)]
        public string Action { get; set; } = "UPDATE"; // UPDATE, DELETE

        public string? OldValues { get; set; } // Dữ liệu trước khi sửa
        public string? NewValues { get; set; } // Dữ liệu sau khi sửa

        public Guid ChangedBy { get; set; } // Người thực hiện thay đổi

        public DateTime ChangedAt { get; set; } = DateTime.UtcNow;
    }
}