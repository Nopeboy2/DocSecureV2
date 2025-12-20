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
        public async Task<IActionResult> GetAll([FromQuery] string? search, [FromQuery] int? folderId)
        {
            // 1. Khởi tạo truy vấn
            var query = _context.Documents
                .Include(d => d.Department)
                .Include(d => d.Folder)
                .AsQueryable();

            // 2. PHÂN QUYỀN DỮ LIỆU
            if (!User.IsInRole("Admin"))
            {
                var userIdStr = _currentUserService.UserId;
                var deptIdStr = _currentUserService.DepartmentId;

                if (Guid.TryParse(userIdStr, out var userId) && int.TryParse(deptIdStr, out var deptId))
                {
                    query = query.Where(d =>
                        d.CreatedBy == userId ||
                        (d.DepartmentId == deptId && d.Status == "Published")
                    );
                }
                else return Ok(new List<object>());
            }

            // 3. TÌM KIẾM & LỌC
            if (!string.IsNullOrEmpty(search))
            {
                query = query.Where(d => d.Title.ToLower().Contains(search.ToLower()));
            }

            if (folderId.HasValue && folderId.Value > 0)
            {
                query = query.Where(d => d.FolderId == folderId.Value);
            }

            // 4. Lấy dữ liệu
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

                    FolderName = doc.Folder?.Name ?? "Chưa phân loại",
                    FolderCode = doc.Folder?.Code ?? "",
                    FolderId = doc.FolderId, // Trả về ID để giao diện bind vào form sửa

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

            int deptId = 0;

            // --- LOGIC PHÂN QUYỀN CHỌN PHÒNG BAN ---
            // 1. Nếu là Admin VÀ có gửi tên phòng ban -> Tìm ID theo tên đó
            if (User.IsInRole("Admin") && !string.IsNullOrEmpty(request.Department))
            {
                var dept = await _context.Departments.FirstOrDefaultAsync(d => d.Name == request.Department);
                if (dept == null) return BadRequest($"Không tìm thấy phòng ban: {request.Department}");
                deptId = dept.Id;
            }
            // 2. Ngược lại (User thường) -> Bắt buộc lấy theo Token
            else
            {
                if (!int.TryParse(_currentUserService.DepartmentId, out deptId))
                    return BadRequest("Không thể xác định phòng ban của bạn. Vui lòng đăng nhập lại.");
            }
            // ----------------------------------------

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
                DepartmentId = deptId,

                FolderId = request.FolderId, // Lưu kho tài liệu

                FileSize = request.File.Length,
                ContentType = request.File.ContentType,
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

            // Check quyền sửa: Admin hoặc Chính chủ
            var userId = Guid.Parse(_currentUserService.UserId!);
            if (!User.IsInRole("Admin") && existingDoc.CreatedBy != userId)
            {
                return StatusCode(403, "Bạn không có quyền sửa văn bản này.");
            }

            existingDoc.Title = request.Title;
            existingDoc.Status = request.Status;

            // --- CẬP NHẬT KHO TÀI LIỆU ---
            existingDoc.FolderId = request.FolderId;
            // -----------------------------

            // Chỉ Admin mới được quyền chuyển văn bản sang phòng ban khác
            if (User.IsInRole("Admin") && !string.IsNullOrEmpty(request.Department))
            {
                var dept = await _context.Departments.FirstOrDefaultAsync(d => d.Name == request.Department);
                if (dept != null) existingDoc.DepartmentId = dept.Id;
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

            _context.Documents.Remove(doc);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Đã xóa văn bản thành công." });
        }
    }

    // DTO Helper Classes
    public class UpdateDocumentDto
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;

        // Bổ sung trường này để nhận ID kho khi sửa
        public int? FolderId { get; set; }
    }
}