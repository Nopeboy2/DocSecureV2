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
    [Authorize] // Yêu cầu đăng nhập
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
                .Include(d => d.Department)
                .OrderByDescending(d => d.CreatedAt)
                .ToListAsync();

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
                    DownloadUrl = downloadUrl,
                    PreviewUrl = previewUrl,
                    doc.CreatedAt,
                    doc.MinioObjectName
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

            // 1. Xử lý Phòng ban (Ưu tiên lấy từ Dropdown UI gửi lên)
            int deptId;
            if (!string.IsNullOrEmpty(request.Department))
            {
                var dept = await _context.Departments.FirstOrDefaultAsync(d => d.Name == request.Department);
                if (dept == null) return BadRequest($"Không tìm thấy phòng ban: {request.Department}");
                deptId = dept.Id;
            }
            else
            {
                // Fallback: Nếu không chọn, lấy theo phòng của User hiện tại
                if (!int.TryParse(_currentUserService.DepartmentId, out deptId))
                    return BadRequest("Vui lòng chọn phòng ban.");
            }

            // 2. Upload file
            using var stream = request.File.OpenReadStream();
            var minioFileName = await _fileStorage.UploadFileAsync(stream, request.File.FileName, request.File.ContentType);

            var userId = Guid.Parse(_currentUserService.UserId!);

            var newDoc = new Document
            {
                Id = Guid.NewGuid(),
                Title = request.Title,
                Status = request.Status,
                MinioObjectName = minioFileName,
                DepartmentId = deptId,
                CreatedBy = userId,
                CreatedAt = DateTime.UtcNow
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

            // 1. Cập nhật thông tin cơ bản (Ai cũng sửa được)
            existingDoc.Title = request.Title;
            existingDoc.Status = request.Status;

            // 2. PHÂN QUYỀN: Chỉ ADMIN mới được đổi Phòng ban
            if (User.IsInRole("Admin") && !string.IsNullOrEmpty(request.Department))
            {
                var dept = await _context.Departments.FirstOrDefaultAsync(d => d.Name == request.Department);
                if (dept != null)
                {
                    existingDoc.DepartmentId = dept.Id;
                }
            }
            // Nếu không phải Admin, code sẽ bỏ qua việc update DepartmentId (giữ nguyên cái cũ)

            _context.Documents.Update(existingDoc);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Cập nhật thành công" });
        }

        // DELETE: api/documents/{id}
        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            // 1. Kiểm tra quyền Admin (Chặt chẽ)
            if (!User.IsInRole("Admin"))
            {
                return StatusCode(403, "Bạn không có quyền xóa văn bản này (Chỉ dành cho Admin).");
            }

            var doc = await _context.Documents.FindAsync(id);
            if (doc == null) return NotFound("Văn bản không tồn tại.");

            // 2. (Tùy chọn) Xóa file vật lý trên MinIO
            // try { await _fileStorage.DeleteFileAsync(doc.MinioObjectName); } catch {}

            // 3. Xóa dữ liệu
            _context.Documents.Remove(doc);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Đã xóa văn bản thành công." });
        }
    }

    // DTO Helper Classes (Giữ nguyên hoặc move sang file riêng)
    public class UpdateDocumentDto
    {
        public Guid Id { get; set; }
        public string Title { get; set; }
        public string Status { get; set; }
        public string Department { get; set; }
    }
}