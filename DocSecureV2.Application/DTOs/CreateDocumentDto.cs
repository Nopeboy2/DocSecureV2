using Microsoft.AspNetCore.Http;
using System.ComponentModel.DataAnnotations;

namespace DocSecureV2.Application.DTOs
{
    public class CreateDocumentDto
    {
        [Required(ErrorMessage = "Vui lòng nhập tiêu đề văn bản")]
        public string Title { get; set; } = string.Empty;

        // Nhận Tên phòng ban từ Dropdown (VD: "Phòng IT")
        // Controller sẽ dùng tên này để tìm ID trong database
        public string Department { get; set; } = string.Empty;

        [Required]
        public string Status { get; set; } = "Draft";

        [Required(ErrorMessage = "Vui lòng chọn file đính kèm")]
        public IFormFile File { get; set; }
        public int? FolderId { get; set; }
    }
}