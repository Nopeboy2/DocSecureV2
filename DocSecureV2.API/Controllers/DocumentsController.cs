using DocSecureV2.Application.DTOs;
using DocSecureV2.Application.Interfaces;
using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using Microsoft.AspNetCore.Authorization; // <--- Cần cái này cho [Authorize]
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DocSecureV2.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize] // <--- QUAN TRỌNG: Bắt buộc phải đăng nhập mới được gọi API này
    public class DocumentsController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ICurrentUserService _currentUserService;
        private readonly IFileStorageService _fileStorage;

        public DocumentsController(AppDbContext context, ICurrentUserService currentUserService, IFileStorageService fileStorage)
        {
            _context = context;
            _currentUserService = currentUserService;
            _fileStorage = fileStorage;
        }

        // GET: api/documents
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var docs = await _context.Documents
                .Include(d => d.Department) // Join bảng Department
                .OrderByDescending(d => d.CreatedAt)
                .ToListAsync();

            var result = new List<object>();
            foreach (var doc in docs)
            {
                // Lấy 2 loại link: Tải về (true) và Xem trước (false)
                var downloadUrl = await _fileStorage.GetPresignedUrlAsync(doc.MinioObjectName, true);
                var previewUrl = await _fileStorage.GetPresignedUrlAsync(doc.MinioObjectName, false);

                result.Add(new
                {
                    doc.Id,
                    doc.Title,
                    doc.Status,
                    // Trả về tên phòng ban (Xử lý null nếu có)
                    DepartmentName = doc.Department?.Name ?? "Chưa phân loại",
                    DownloadUrl = downloadUrl,
                    PreviewUrl = previewUrl,
                    doc.CreatedAt,
                    doc.MinioObjectName // Frontend cần cái này để check đuôi file (.pdf, .docx...)
                });
            }

            return Ok(result);
        }

        // POST: api/documents
        [HttpPost]
        public async Task<IActionResult> Create([FromForm] CreateDocumentDto request)
        {
            // Validate đầu vào
            if (request.File == null || request.File.Length == 0)
                return BadRequest("Vui lòng chọn file");

            // 1. Upload file lên MinIO
            // minioFileName trả về sẽ là: GUID + Đuôi file gốc (VD: ... .docx)
            using var stream = request.File.OpenReadStream();
            var minioFileName = await _fileStorage.UploadFileAsync(stream, request.File.FileName, request.File.ContentType);

            // 2. Lấy thông tin User từ Token (Nhờ có [Authorize] nên không sợ null)
            var userId = Guid.Parse(_currentUserService.UserId!);
            var deptId = int.Parse(_currentUserService.DepartmentId!);

            // 3. Tạo Entity
            var newDoc = new Document
            {
                Id = Guid.NewGuid(),
                Title = request.Title,
                Status = request.Status,
                MinioObjectName = minioFileName, // Lưu tên file chính xác từ MinIO
                DepartmentId = deptId,
                CreatedBy = userId,
                CreatedAt = DateTime.UtcNow
            };

            // 4. Lưu vào Database
            _context.Documents.Add(newDoc);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Upload thành công", DocId = newDoc.Id });
        }
    }
}