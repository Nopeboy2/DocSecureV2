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

        // GET: api/documents?search=...&fromDate=...&toDate=...
        [HttpGet]
        public async Task<IActionResult> GetAll(
            [FromQuery] string? search,
            [FromQuery] int? folderId,
            [FromQuery] DateTime? fromDate, // --- MỚI: Từ ngày ---
            [FromQuery] DateTime? toDate,   // --- MỚI: Đến ngày ---
            [FromQuery] int pageIndex = 1,
            [FromQuery] int pageSize = 10)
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
                else return Ok(new { Data = new List<object>(), Meta = new { TotalCount = 0 } });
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

            // --- LỌC THEO NGÀY (MỚI) ---
            if (fromDate.HasValue)
            {
                // Chuyển về UTC để so sánh với DB (nếu DB lưu UTC)
                // Lấy đầu ngày (00:00:00)
                var f = DateTime.SpecifyKind(fromDate.Value.Date, DateTimeKind.Utc);
                query = query.Where(d => d.CreatedAt >= f);
            }

            if (toDate.HasValue)
            {
                // Lấy cuối ngày (23:59:59)
                var t = DateTime.SpecifyKind(toDate.Value.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc);
                query = query.Where(d => d.CreatedAt <= t);
            }
            // ---------------------------

            // 4. ĐẾM TỔNG SỐ
            var totalCount = await query.CountAsync();

            // 5. PHÂN TRANG
            var docs = await query
                .OrderByDescending(d => d.CreatedAt)
                .Skip((pageIndex - 1) * pageSize)
                .Take(pageSize)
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
                    FolderName = doc.Folder?.Name ?? "Chưa phân loại",
                    FolderCode = doc.Folder?.Code ?? "",
                    FolderId = doc.FolderId,
                    DownloadUrl = downloadUrl,
                    PreviewUrl = previewUrl,
                    doc.CreatedAt,
                    doc.MinioObjectName,
                    Size = doc.FileSize,
                    CreatedBy = doc.CreatedBy
                });
            }

            // 6. TRẢ VỀ KẾT QUẢ
            return Ok(new
            {
                Data = result,
                Meta = new
                {
                    TotalCount = totalCount,
                    PageIndex = pageIndex,
                    PageSize = pageSize,
                    TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize)
                }
            });
        }

        // ... (Giữ nguyên các hàm POST, PUT, DELETE cũ) ...
        // POST: api/documents
        [HttpPost]
        public async Task<IActionResult> Create([FromForm] CreateDocumentDto request)
        {
            if (request.File == null || request.File.Length == 0) return BadRequest("Vui lòng chọn file");
            if (!int.TryParse(_currentUserService.DepartmentId, out int deptId)) return BadRequest("Không thể xác định phòng ban.");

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
                FolderId = request.FolderId,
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

            var userId = Guid.Parse(_currentUserService.UserId!);
            if (!User.IsInRole("Admin") && existingDoc.CreatedBy != userId) return StatusCode(403, "Bạn không có quyền sửa.");

            existingDoc.Title = request.Title;
            existingDoc.Status = request.Status;
            existingDoc.FolderId = request.FolderId;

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
            if (!User.IsInRole("Admin")) return StatusCode(403, "Chỉ Admin mới được xóa.");
            var doc = await _context.Documents.FindAsync(id);
            if (doc == null) return NotFound();
            _context.Documents.Remove(doc);
            await _context.SaveChangesAsync();
            return Ok(new { Message = "Đã xóa" });
        }
    }
}