using DocSecureV2.Application.DTOs;
using DocSecureV2.Application.Interfaces;
using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace DocSecureV2.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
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
            // 1. Khởi tạo truy vấn
            var query = _context.Documents
                .Include(d => d.Department)
                .Include(d => d.Folder) // Quan trọng: Join bảng Folder để lấy tên kho
                .AsQueryable();

            // 2. PHÂN QUYỀN DỮ LIỆU (Data Authorization)
            // Nếu không phải Admin, chỉ được xem văn bản liên quan đến mình
            if (!User.IsInRole("Admin"))
            {
                var userIdStr = _currentUserService.UserId;
                var deptIdStr = _currentUserService.DepartmentId;

                if (Guid.TryParse(userIdStr, out var userId) && int.TryParse(deptIdStr, out var deptId))
                {
                    // Logic: Xem văn bản của chính mình tạo HOẶC văn bản Public của phòng mình
                    query = query.Where(d =>
                        d.CreatedBy == userId ||
                        (d.DepartmentId == deptId && d.Status == "Published")
                    );
                }
                else
                {
                    return Ok(new List<object>()); // Token lỗi -> Trả về rỗng
                }
            }

            // 3. Lấy dữ liệu
            var docs = await query.OrderByDescending(d => d.CreatedAt).ToListAsync();

            var result = new List<object>();
            foreach (var doc in docs)
            {
                var downloadUrl = await _fileStorage.GetPresignedUrlAsync(doc.MinioObjectName, true);
                var previewUrl = await _fileStorage.GetPresignedUrlAsync(doc.MinioObjectName, false);

                result.Add(new
                {
                    doc.Id,
                    doc.Title,
                    doc.Status,
                    Department = doc.Department?.Name ?? "Chưa phân loại",

                    // Thêm thông tin Kho
                    FolderName = doc.Folder?.Name ?? "Chưa phân loại",
                    FolderCode = doc.Folder?.Code ?? "",

                    DownloadUrl = downloadUrl,
                    PreviewUrl = previewUrl,
                    doc.CreatedAt,
                    doc.MinioObjectName,
                    Size = doc.FileSize,
                    CreatedBy = doc.CreatedBy
                });
            }

            return Ok(result);
        }

        // POST: api/documents
        [HttpPost]
        public async Task<IActionResult> Create([FromForm] CreateDocumentDto request)
        {
            if (request.File == null || request.File.Length == 0)
                return BadRequest("Vui lòng chọn file");

            // --- THAY ĐỔI LOGIC: CỐ ĐỊNH PHÒNG BAN THEO TÀI KHOẢN ---
            // Bất kể giao diện gửi lên gì, Backend sẽ tự lấy ID phòng ban từ Token của người dùng.
            // Điều này ngăn chặn việc User phòng IT giả mạo request để up bài cho phòng Kế toán.
            if (!int.TryParse(_currentUserService.DepartmentId, out int deptId))
            {
                return BadRequest("Không thể xác định phòng ban của bạn. Vui lòng đăng nhập lại.");
            }
            // --------------------------------------------------------

            // Upload MinIO
            using var stream = request.File.OpenReadStream();
            var minioFileName = await _fileStorage.UploadFileAsync(stream, request.File.FileName, request.File.ContentType);

            var userId = Guid.Parse(_currentUserService.UserId!);

            var newDoc = new Document
            {
                Id = Guid.NewGuid(),
                Title = request.Title,
                Status = request.Status,
                MinioObjectName = minioFileName,

                DepartmentId = deptId, // Luôn dùng ID chính chủ
                FolderId = request.FolderId, // Kho tài liệu (nếu có)

                FileSize = request.File.Length,
                ContentType = request.File.ContentType,
                CreatedBy = userId,
                CreatedAt = DateTime.UtcNow.AddHours(7)
            };

            _context.Documents.Add(newDoc);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Upload thành công", DocId = newDoc.Id });
        }

        // PUT: api/documents/{id}
        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateDocumentDto request)
        {
            if (id != request.Id) return BadRequest("ID không khớp");

            var existingDoc = await _context.Documents.FindAsync(id);
            if (existingDoc == null) return NotFound("Không tìm thấy văn bản");

            // Check quyền sửa: Admin hoặc Chính chủ
            var userId = Guid.Parse(_currentUserService.UserId!);
            if (!User.IsInRole("Admin") && existingDoc.CreatedBy != userId)
            {
                return StatusCode(403, "Bạn không có quyền sửa văn bản này.");
            }

            existingDoc.Title = request.Title;
            existingDoc.Status = request.Status;

            // Chỉ Admin mới được quyền chuyển văn bản sang phòng ban khác
            if (User.IsInRole("Admin") && !string.IsNullOrEmpty(request.Department))
            {
                var dept = await _context.Departments.FirstOrDefaultAsync(d => d.Name == request.Department);
                if (dept != null)
                {
                    existingDoc.DepartmentId = dept.Id;
                }
            }

            _context.Documents.Update(existingDoc);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Cập nhật thành công" });
        }

        // DELETE: api/documents/{id}
        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            // Chỉ Admin mới được xóa
            if (!User.IsInRole("Admin"))
            {
                return StatusCode(403, "Bạn không có quyền xóa văn bản này (Chỉ dành cho Admin).");
            }

            var doc = await _context.Documents.FindAsync(id);
            if (doc == null) return NotFound("Văn bản không tồn tại.");

            // Xóa file trên MinIO (nếu cần)
            // try { await _fileStorage.DeleteFileAsync(doc.MinioObjectName); } catch {}

            _context.Documents.Remove(doc);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Đã xóa văn bản thành công." });
        }
    }
}