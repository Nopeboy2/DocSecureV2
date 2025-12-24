using System;

namespace DocSecureV2.Application.DTOs
{
    public class UpdateDocumentDto
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;

        // Nhận tên phòng ban mới nếu Admin muốn thay đổi
        public string Department { get; set; } = string.Empty;
        public int? FolderId { get; set; }
    }
}