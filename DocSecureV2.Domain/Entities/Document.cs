using System;
using System.Collections.Generic;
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

        [Required]
        public string MinioObjectName { get; set; } = string.Empty;

        [MaxLength(100)]
        public string ContentType { get; set; } = "application/octet-stream";

        public long FileSize { get; set; } = 0;

        [Required]
        [MaxLength(20)]
        public string Status { get; set; } = "Draft";

        public int DepartmentId { get; set; }
        [ForeignKey("DepartmentId")]
        public Department? Department { get; set; }

        public int? FolderId { get; set; }
        [ForeignKey("FolderId")]
        public DocumentFolder? Folder { get; set; }

        public Guid CreatedBy { get; set; }
        [ForeignKey("CreatedBy")]
        public User? Creator { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // --- CỘT MỚI CHO AI ---
        [MaxLength(4000)] // Lưu nội dung tóm tắt (đủ dài cho khoảng 500-1000 từ)
        public string? Summary { get; set; }

        public bool IsAnalyzed { get; set; } = false; // Đánh dấu đã phân tích chưa
        // ---------------------
        public bool IsDeleted { get; set; } = false;  // xóa mềm
        public DateTime? DeletedAt { get; set; }
        public ICollection<DocumentShare> DocumentShares { get; set; } = new List<DocumentShare>();
    }
}