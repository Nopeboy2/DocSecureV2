using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace DocSecureV2.Domain.Entities
{
    [Table("DocumentShares")]
    public class DocumentShare
    {
        [Key]
        public int Id { get; set; }

        public Guid DocumentId { get; set; }
        [ForeignKey("DocumentId")]
        public Document? Document { get; set; }

        // Chia sẻ cho phòng ban nào?
        public int DepartmentId { get; set; }
        [ForeignKey("DepartmentId")]
        public Department? Department { get; set; }

        public Guid SharedBy { get; set; } // Người thực hiện chia sẻ (Audit)
        public DateTime SharedAt { get; set; } = DateTime.UtcNow;
    }
}