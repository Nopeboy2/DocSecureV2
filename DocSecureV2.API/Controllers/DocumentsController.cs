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
            var docs = await _context.Documents
                .Include(d => d.Department) // Join bảng Department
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
                    // Trả về tên phòng ban
                    Department = doc.Department?.Name ?? "Chưa phân loại",
                    DownloadUrl = downloadUrl,
                    PreviewUrl = previewUrl,
                    doc.CreatedAt,
                    doc.MinioObjectName
                });
            }

            return Ok(result);
        }

        // POST: api/documents (Tạo mới)
        [HttpPost]
        public async Task<IActionResult> Create([FromForm] CreateDocumentDto request)
        {
            if (request.File == null || request.File.Length == 0)
                return BadRequest("Vui lòng chọn file");

            using var stream = request.File.OpenReadStream();
            var minioFileName = await _fileStorage.UploadFileAsync(stream, request.File.FileName, request.File.ContentType);

            var userId = Guid.Parse(_currentUserService.UserId!);

            // Mặc định tạo mới sẽ lấy phòng ban của người dùng hiện tại
            var deptId = int.Parse(_currentUserService.DepartmentId!);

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

        // PUT: api/documents/{id} (Cập nhật - Có phân quyền Admin)
        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateDocumentDto request)
        {
            // 1. Kiểm tra ID
            if (id != request.Id)
                return BadRequest("ID không khớp");

            // 2. Tìm văn bản
            var existingDoc = await _context.Documents.FindAsync(id);
            if (existingDoc == null)
                return NotFound("Không tìm thấy văn bản");

            // 3. Cập nhật thông tin cơ bản (Ai cũng sửa được)
            existingDoc.Title = request.Title;
            existingDoc.Status = request.Status;

            // 4. PHÂN QUYỀN: Chỉ Admin mới được đổi phòng ban
            // User.IsInRole("Admin") kiểm tra claim role trong Token
            if (User.IsInRole("Admin"))
            {
                // Tìm ID phòng ban dựa trên tên gửi lên (Vì DTO nhận string name từ Dropdown)
                // Lưu ý: Đảm bảo bảng Departments có cột Name khớp với value trong Dropdown
                var dept = await _context.Departments.FirstOrDefaultAsync(d => d.Name == request.Department);
                if (dept != null)
                {
                    existingDoc.DepartmentId = dept.Id;
                }
            }
            // Nếu không phải Admin -> Code sẽ bỏ qua đoạn trên, giữ nguyên DepartmentId cũ

            // 5. Lưu thay đổi
            _context.Documents.Update(existingDoc);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Cập nhật thành công" });
        }

        // DELETE: api/documents/{id} (Xóa - Chỉ Admin)
        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            // 1. Kiểm tra quyền Admin
            if (!User.IsInRole("Admin"))
            {
                return StatusCode(403, "Bạn không có quyền xóa văn bản này (Cần quyền Admin).");
            }

            // 2. Tìm văn bản
            var doc = await _context.Documents.FindAsync(id);
            if (doc == null)
            {
                return NotFound("Văn bản không tồn tại.");
            }

            // 3. Xóa khỏi Database
            _context.Documents.Remove(doc);
            await _context.SaveChangesAsync();

            // (Tùy chọn) Xóa file khỏi MinIO nếu cần thiết:
            // await _fileStorage.DeleteFileAsync(doc.MinioObjectName);

            return Ok(new { Message = "Đã xóa văn bản thành công." });
        }
    }

    public class UpdateDocumentDto
    {
        public Guid Id { get; set; }
        public string Title { get; set; }
        public string Status { get; set; }
        public string Department { get; set; }
    }
}