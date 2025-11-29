using Microsoft.AspNetCore.Http; // Nhớ using cái này

namespace DocSecureV2.Application.DTOs
{
    public class CreateDocumentDto
    {
        public string Title { get; set; } = string.Empty;
        public string Status { get; set; } = "Draft";
        public IFormFile? File { get; set; } // <--- Thêm trường này để nhận file
    }
}