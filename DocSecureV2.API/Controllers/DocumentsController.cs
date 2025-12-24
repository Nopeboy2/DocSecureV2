using DocSecureV2.Application.DTOs;
using DocSecureV2.Application.Interfaces;
using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using DocSecureV2.Infrastructure.AI;
using MailKit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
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
        private readonly ILogger<DocumentsController> _logger;
        private readonly IAiService _aiService;
        public DocumentsController(
            AppDbContext context,
            ICurrentUserService currentUserService,
            IFileStorageService fileStorage,
            ILogger<DocumentsController> logger, 
            IAiService aiService)
        {
            _context = context;
            _currentUserService = currentUserService;
            _fileStorage = fileStorage;
            _logger = logger;
            _aiService = aiService;
        }
        [HttpPost("{id}/analyze")]
        public async Task<IActionResult> AnalyzeDocument(Guid id)
        {
            // Tìm văn bản
            var doc = await _context.Documents.FindAsync(id);
            if (doc == null) return NotFound("Văn bản không tồn tại");

            // Kiểm tra nếu đã phân tích rồi thì trả về kết quả cũ (Cache)
            if (doc.IsAnalyzed && !string.IsNullOrEmpty(doc.Summary))
            {
                return Ok(new { Summary = doc.Summary, Cached = true });
            }

            string summary = "";
            try
            {
                // Lấy stream file từ MinIO
                var stream = await _fileStorage.GetFileStreamAsync(doc.MinioObjectName);

                // Tạo câu lệnh (Prompt) tùy theo loại file
                string prompt = "";
                if (doc.ContentType.StartsWith("image/"))
                {
                    prompt = "Bạn là trợ lý ảo. Hãy phân tích hình ảnh này và tóm tắt nội dung chính thành 3-5 gạch đầu dòng bằng tiếng Việt.";
                }
                else
                {
                    prompt = $"Tài liệu có tiêu đề: '{doc.Title}'. Hãy tóm tắt nội dung chính hoặc ý nghĩa của tài liệu này thành 3-5 ý quan trọng bằng tiếng Việt. Bỏ qua các chi tiết thừa.";
                }

                // Gọi AI Service để xử lý
                summary = await _aiService.AnalyzeContentAsync(stream, doc.ContentType, prompt);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi phân tích AI");
                summary = "Không thể đọc nội dung file để phân tích (Lỗi file hoặc kết nối).";
            }

            // Lưu kết quả vào Database
            doc.Summary = summary;
            doc.IsAnalyzed = true;
            await _context.SaveChangesAsync();

            // Ghi log hành động (Optional)
            // await LogAction(doc.Id, doc.Title, "AI_ANALYZE", "Sử dụng AI tóm tắt nội dung.");

            return Ok(new { Summary = summary, Cached = false });
        }
        // GET: api/documents
        [HttpGet]
        public async Task<IActionResult> GetAll(
            [FromQuery] string? search,
            [FromQuery] int? folderId,
            [FromQuery] DateTime? fromDate,
            [FromQuery] DateTime? toDate,
            [FromQuery] int pageIndex = 1,
            [FromQuery] int pageSize = 10)
        {
            try
            {
                var query = _context.Documents
                    .Include(d => d.Department)
                    .Include(d => d.Folder)
                    .Include(d => d.DocumentShares) // Include chia sẻ
                    .AsQueryable();

                // 1. PHÂN QUYỀN DỮ LIỆU
                if (!User.IsInRole("Admin"))
                {
                    var userIdStr = _currentUserService.UserId;
                    var deptIdStr = _currentUserService.DepartmentId;

                    if (Guid.TryParse(userIdStr, out var userId) && int.TryParse(deptIdStr, out var deptId))
                    {
                        // Logic hiển thị:
                        // - Chính chủ tạo ra.
                        // - HOẶC (Đã Public VÀ (Cùng phòng HOẶC Được chia sẻ cho phòng mình))
                        query = query.Where(d =>
                            d.CreatedBy == userId ||
                            (d.Status == "Published" && (d.DepartmentId == deptId || d.DocumentShares.Any(s => s.DepartmentId == deptId)))
                        );
                    }
                    else return Ok(new { Data = new List<object>(), Meta = new { TotalCount = 0 } });
                }

                // 2. LỌC DỮ LIỆU
                if (!string.IsNullOrEmpty(search))
                    query = query.Where(d => d.Title.ToLower().Contains(search.ToLower()));

                if (folderId.HasValue && folderId.Value > 0)
                    query = query.Where(d => d.FolderId == folderId.Value);

                if (fromDate.HasValue)
                {
                    var f = DateTime.SpecifyKind(fromDate.Value.Date, DateTimeKind.Utc);
                    query = query.Where(d => d.CreatedAt >= f);
                }

                if (toDate.HasValue)
                {
                    // Lấy đến cuối ngày (nhỏ hơn ngày hôm sau)
                    var t = DateTime.SpecifyKind(toDate.Value.Date.AddDays(1), DateTimeKind.Utc);
                    query = query.Where(d => d.CreatedAt < t);
                }

                // 3. PHÂN TRANG
                var totalCount = await query.CountAsync();
                var docs = await query
                    .OrderByDescending(d => d.CreatedAt)
                    .Skip((pageIndex - 1) * pageSize)
                    .Take(pageSize)
                    .ToListAsync();

                var result = new List<object>();
                foreach (var doc in docs)
                {
                    var previewUrl = await _fileStorage.GetPresignedUrlAsync(doc.MinioObjectName, false);
                    var dateStr = doc.CreatedAt.AddHours(7).ToString("dd/MM/yyyy");
                    var sharedDeptIds = doc.DocumentShares.Select(s => s.DepartmentId).ToList();

                    result.Add(new
                    {
                        doc.Id,
                        doc.Title,
                        doc.Status,
                        Department = doc.Department?.Name ?? "Chưa phân loại",
                        FolderName = doc.Folder?.Name ?? "Chưa phân loại",
                        FolderCode = doc.Folder?.Code ?? "",
                        FolderId = doc.FolderId,
                        DownloadUrl = "", // Rỗng để ép Frontend gọi API Download
                        PreviewUrl = previewUrl,
                        CreatedDateStr = dateStr,
                        doc.MinioObjectName,
                        Size = doc.FileSize,
                        CreatedBy = doc.CreatedBy,
                        SharedDeptIds = sharedDeptIds
                    });
                }

                return Ok(new
                {
                    Data = result,
                    Meta = new { TotalCount = totalCount, PageIndex = pageIndex, PageSize = pageSize, TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize) }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi tại API GetAll Documents");
                return StatusCode(500, "Lỗi server.");
            }
        }

        // --- API LẤY LOG (CHO ADMIN) ---
        [HttpGet("logs")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetLogs([FromQuery] int pageIndex = 1, [FromQuery] int pageSize = 20)
        {
            try
            {
                var query = _context.DocumentAuditLogs.AsQueryable();
                var totalCount = await query.CountAsync();

                var logs = await query
                    .OrderByDescending(l => l.Timestamp)
                    .Skip((pageIndex - 1) * pageSize)
                    .Take(pageSize)
                    .ToListAsync();

                return Ok(new
                {
                    Data = logs,
                    Meta = new { TotalCount = totalCount, PageIndex = pageIndex, PageSize = pageSize, TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize) }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi lấy Audit Logs");
                return StatusCode(500, "Lỗi server.");
            }
        }

        // --- API DOWNLOAD & GHI LOG ---
        [HttpGet("{id}/download-link")]
        public async Task<IActionResult> GetDownloadLink(Guid id)
        {
            try
            {
                var doc = await _context.Documents
                    .Include(d => d.DocumentShares)
                    .FirstOrDefaultAsync(d => d.Id == id);

                if (doc == null) return NotFound("Văn bản không tồn tại");

                if (!Guid.TryParse(_currentUserService.UserId, out var userId))
                    return Unauthorized("Vui lòng đăng nhập lại.");

                int userDeptId = 0;
                int.TryParse(_currentUserService.DepartmentId, out userDeptId);
                bool isAdmin = User.IsInRole("Admin");

                // Check quyền tải
                if (!isAdmin && doc.CreatedBy != userId)
                {
                    bool isSameDept = doc.DepartmentId == userDeptId;
                    bool isShared = doc.DocumentShares.Any(s => s.DepartmentId == userDeptId);

                    if (doc.Status != "Published" || (!isSameDept && !isShared))
                    {
                        return StatusCode(403, "Bạn không có quyền tải văn bản này.");
                    }
                }

                // GHI LOG
                await LogAction(doc.Id, doc.Title, "DOWNLOAD", "Người dùng tải xuống tài liệu.");

                var url = await _fileStorage.GetPresignedUrlAsync(doc.MinioObjectName, true);
                return Ok(new { DownloadUrl = url });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi lấy link download.");
                return StatusCode(500, "Lỗi hệ thống.");
            }
        }

        // --- API CHIA SẺ VĂN BẢN ---
        [HttpPost("share")]
        public async Task<IActionResult> ShareDocument([FromBody] ShareDocumentDto req)
        {
            var doc = await _context.Documents.Include(d => d.DocumentShares).FirstOrDefaultAsync(d => d.Id == req.DocumentId);
            if (doc == null) return NotFound("Văn bản không tồn tại");

            if (!Guid.TryParse(_currentUserService.UserId, out var userId)) return Unauthorized();
            if (!User.IsInRole("Admin") && doc.CreatedBy != userId) return StatusCode(403, "Không có quyền chia sẻ.");

            _context.DocumentShares.RemoveRange(doc.DocumentShares);

            if (req.DepartmentIds != null && req.DepartmentIds.Any())
            {
                foreach (var deptId in req.DepartmentIds)
                {
                    if (deptId == doc.DepartmentId) continue;
                    _context.DocumentShares.Add(new DocumentShare
                    {
                        DocumentId = doc.Id,
                        DepartmentId = deptId,
                        SharedBy = userId,
                        SharedAt = DateTime.UtcNow
                    });
                }
            }

            await _context.SaveChangesAsync();
            await LogAction(doc.Id, doc.Title, "SHARE", $"Cập nhật chia sẻ cho {req.DepartmentIds?.Count ?? 0} phòng ban.");

            return Ok(new { Message = "Cập nhật chia sẻ thành công!" });
        }

        // POST: Create
        [HttpPost]
        public async Task<IActionResult> Create([FromForm] CreateDocumentDto request)
        {
            if (request.File == null || request.File.Length == 0) return BadRequest("Vui lòng chọn file");

            int deptId = 0;
            if (User.IsInRole("Admin") && !string.IsNullOrEmpty(request.Department))
            {
                var dept = await _context.Departments.FirstOrDefaultAsync(d => d.Name == request.Department);
                if (dept != null) deptId = dept.Id;
            }
            if (deptId == 0 && !int.TryParse(_currentUserService.DepartmentId, out deptId)) return BadRequest("Lỗi xác định phòng ban.");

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

            // GHI LOG
            await LogAction(newDoc.Id, newDoc.Title, "CREATE", $"File: {request.File.FileName}");
            return Ok(new { Message = "Thành công", DocId = newDoc.Id });
        }

        // PUT: Update
        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateDocumentDto request)
        {
            if (id != request.Id) return BadRequest("ID không khớp");
            var doc = await _context.Documents.FindAsync(id);
            if (doc == null) return NotFound();

            var userId = Guid.Parse(_currentUserService.UserId!);
            if (!User.IsInRole("Admin") && doc.CreatedBy != userId) return StatusCode(403, "Không có quyền sửa.");

            var oldTitle = doc.Title;

            doc.Title = request.Title;
            doc.Status = request.Status;
            doc.FolderId = request.FolderId;

            if (User.IsInRole("Admin") && !string.IsNullOrEmpty(request.Department))
            {
                var dept = await _context.Departments.FirstOrDefaultAsync(d => d.Name == request.Department);
                if (dept != null) doc.DepartmentId = dept.Id;
            }

            _context.Documents.Update(doc);
            await _context.SaveChangesAsync();

            // GHI LOG
            await LogAction(doc.Id, doc.Title, "UPDATE", $"Cập nhật: '{oldTitle}' -> '{request.Title}'");
            return Ok(new { Message = "Cập nhật thành công" });
        }

        // DELETE: Delete
        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            if (!User.IsInRole("Admin")) return StatusCode(403, "Chỉ Admin xóa.");
            var doc = await _context.Documents.FindAsync(id);
            if (doc == null) return NotFound();

            var title = doc.Title;
            _context.Documents.Remove(doc);
            await _context.SaveChangesAsync();

            // GHI LOG
            await LogAction(id, title, "DELETE", "Xóa vĩnh viễn.");
            return Ok(new { Message = "Đã xóa" });
        }

        // --- Helper Ghi Log ---
        private async Task LogAction(Guid docId, string title, string action, string details)
        {
            try
            {
                Guid.TryParse(_currentUserService.UserId, out var userId);
                var userName = User.Identity?.Name ?? "Unknown";

                var log = new DocumentAuditLog
                {
                    DocumentId = docId,
                    DocumentTitle = title,
                    Action = action,
                    UserId = userId,
                    UserName = userName,
                    Details = details,
                    Timestamp = DateTime.UtcNow
                };

                _context.DocumentAuditLogs.Add(log);
                await _context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "[AUDIT ERROR] Không thể ghi log.");
            }
        }
    }
}