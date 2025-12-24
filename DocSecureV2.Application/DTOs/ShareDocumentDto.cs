using System;
using System.Collections.Generic;

namespace DocSecureV2.Application.DTOs
{
    public class ShareDocumentDto
    {
        // ID của văn bản cần chia sẻ
        public Guid DocumentId { get; set; }

        // Danh sách ID các phòng ban được chọn để chia sẻ
        // Ví dụ: [1, 5, 8] (Chia sẻ cho phòng IT, Kế toán, Nhân sự)
        public List<int> DepartmentIds { get; set; } = new List<int>();
    }
}