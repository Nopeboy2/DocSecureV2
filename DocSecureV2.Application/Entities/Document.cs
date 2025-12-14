using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DocSecureV2.Domain.Entities
{
    [Table("Documents")]
    public class Document
    {
        [Key]
        public Guid Id { get; set; }

        [Required]
        [MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        // Tên file lưu trữ vật lý trên MinIO/Server
        [Required]
        public string MinioObjectName { get; set; } = string.Empty;

        [MaxLength(100)]
        public string ContentType { get; set; } = "application/octet-stream";

        public long FileSize { get; set; } = 0;

        [Required]
        [MaxLength(20)]
        public string Status { get; set; } = "Draft"; // Draft, Published

        // --- CÁC TRƯỜNG LIÊN KẾT ---

        public int DepartmentId { get; set; }
        [ForeignKey("DepartmentId")]
        public Department? Department { get; set; }

        // --- BỔ SUNG DÒNG NÀY ĐỂ SỬA LỖI ---
        public int? FolderId { get; set; } // Cho phép null (văn bản chưa phân loại)
        [ForeignKey("FolderId")]
        public DocumentFolder? Folder { get; set; }
        // ----------------------------------

        public Guid CreatedBy { get; set; }
        [ForeignKey("CreatedBy")]
        public User? Creator { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow.AddHours(7);
    }
}