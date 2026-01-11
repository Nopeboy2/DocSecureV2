using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DocSecureV2.Domain.Entities
{
    [Table("DocumentAuditLogs")]
    public class DocumentAuditLog
    {
        [Key]
        public int Id { get; set; }

        public Guid DocumentId { get; set; }
        public string DocumentTitle { get; set; } = string.Empty;

        [Required]
        [MaxLength(50)]
        public string Action { get; set; } = string.Empty; // CREATE, UPDATE, DELETE, DOWNLOAD

        public Guid UserId { get; set; }
        public string UserName { get; set; } = string.Empty; // Lưu tên tại thời điểm log

        [MaxLength(500)]
        public string? Details { get; set; } // Ghi chú thêm (VD: Sửa tên từ A sang B)

        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }
}