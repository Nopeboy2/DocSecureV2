using DocSecureV2.Application.DTOs;
using DocSecureV2.Application.Interfaces;
using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using DocSecureV2.Infrastructure.AI;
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
                    .Include(d => d.DocumentShares)
                    .AsQueryable();

                // 1. PHÂN QUYỀN XEM
                if (!User.IsInRole("Admin"))
                {
                    var userIdStr = _currentUserService.UserId;

                    if (Guid.TryParse(userIdStr, out var userId))
                    {
                        // Lấy phòng ban HIỆN TẠI từ DB (để tránh token cũ)
                        var currentUser = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
                        var currentDeptId = currentUser?.DepartmentId ?? 0;

                        // Logic Xem: 
                        // 1. Chính chủ (vẫn cho xem lại bài cũ)
                        // 2. Thuộc phòng hiện tại (Published)
                        // 3. Được chia sẻ cho phòng hiện tại (Published)
                        query = query.Where(d =>
                            d.CreatedBy == userId ||
                            (d.Status == "Published" && (d.DepartmentId == currentDeptId || d.DocumentShares.Any(s => s.DepartmentId == currentDeptId)))
                        );
                    }
                    else return Ok(new { Data = new List<object>(), Meta = new { TotalCount = 0 } });
                }

                // 2. LỌC
                if (!string.IsNullOrEmpty(search)) query = query.Where(d => d.Title.ToLower().Contains(search.ToLower()));
                if (folderId.HasValue && folderId.Value > 0) query = query.Where(d => d.FolderId == folderId.Value);
                if (fromDate.HasValue) query = query.Where(d => d.CreatedAt >= DateTime.SpecifyKind(fromDate.Value.Date, DateTimeKind.Utc));
                if (toDate.HasValue) query = query.Where(d => d.CreatedAt <= DateTime.SpecifyKind(toDate.Value.Date.AddDays(1), DateTimeKind.Utc));

                // 3. PHÂN TRANG
                var totalCount = await query.CountAsync();
                var docs = await query.OrderByDescending(d => d.CreatedAt).Skip((pageIndex - 1) * pageSize).Take(pageSize).ToListAsync();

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
                        DepartmentId = doc.DepartmentId, // --- QUAN TRỌNG: Trả về ID phòng để UI check ---
                        FolderName = doc.Folder?.Name ?? "Chưa phân loại",
                        FolderId = doc.FolderId,
                        DownloadUrl = "",
                        PreviewUrl = previewUrl,
                        CreatedDateStr = dateStr,
                        doc.MinioObjectName,
                        Size = doc.FileSize,
                        CreatedBy = doc.CreatedBy,
                        SharedDeptIds = sharedDeptIds,
                        Summary = doc.Summary,
                        IsAnalyzed = doc.IsAnalyzed
                    });
                }

                return Ok(new { Data = result, Meta = new { TotalCount = totalCount, PageIndex = pageIndex, PageSize = pageSize, TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize) } });
            }
            catch (Exception ex) { _logger.LogError(ex, "GetAll Error"); return StatusCode(500, "Lỗi server."); }
        }

        // --- SỬA LOGIC UPDATE (CHẶN NẾU KHÁC PHÒNG) ---
        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateDocumentDto request)
        {
            if (id != request.Id) return BadRequest("ID không khớp");
            var doc = await _context.Documents.FindAsync(id);
            if (doc == null) return NotFound();

            if (!Guid.TryParse(_currentUserService.UserId, out var userId)) return Unauthorized();

            // Lấy thông tin user mới nhất từ DB
            var currentUser = await _context.Users.FindAsync(userId);
            int userCurrentDeptId = currentUser?.DepartmentId ?? 0;
            bool isAdmin = User.IsInRole("Admin");

            if (!isAdmin)
            {
                // Phải là người tạo
                if (doc.CreatedBy != userId)
                    return StatusCode(403, "Bạn không có quyền sửa văn bản này.");

                // VÀ Phải đang ở đúng phòng ban sở hữu văn bản
                if (doc.DepartmentId != userCurrentDeptId)
                    return StatusCode(403, "Bạn đã chuyển phòng ban. Quyền chỉnh sửa tài liệu phòng ban cũ đã bị thu hồi.");
            }

            var oldTitle = doc.Title;
            doc.Title = request.Title;
            doc.Status = request.Status;
            doc.FolderId = request.FolderId;

            if (isAdmin && !string.IsNullOrEmpty(request.Department))
            {
                var dept = await _context.Departments.FirstOrDefaultAsync(d => d.Name == request.Department);
                if (dept != null) doc.DepartmentId = dept.Id;
            }

            _context.Documents.Update(doc);
            await _context.SaveChangesAsync();
            await LogAction(doc.Id, doc.Title, "UPDATE", $"Cập nhật: '{oldTitle}' -> '{request.Title}'");
            return Ok(new { Message = "Cập nhật thành công" });
        }

        // --- SỬA LOGIC SHARE (CHẶN NẾU KHÁC PHÒNG) ---
        [HttpPost("share")]
        public async Task<IActionResult> ShareDocument([FromBody] ShareDocumentDto req)
        {
            var doc = await _context.Documents.Include(d => d.DocumentShares).FirstOrDefaultAsync(d => d.Id == req.DocumentId);
            if (doc == null) return NotFound();

            if (!Guid.TryParse(_currentUserService.UserId, out var userId)) return Unauthorized();

            var currentUser = await _context.Users.FindAsync(userId);
            int userCurrentDeptId = currentUser?.DepartmentId ?? 0;
            bool isAdmin = User.IsInRole("Admin");

            if (!isAdmin)
            {
                if (doc.CreatedBy != userId)
                    return StatusCode(403, "Bạn không có quyền chia sẻ văn bản này.");

                // Chặn nếu khác phòng
                if (doc.DepartmentId != userCurrentDeptId)
                    return StatusCode(403, "Bạn đã chuyển phòng ban. Quyền chia sẻ tài liệu phòng ban cũ đã bị thu hồi.");
            }

            _context.DocumentShares.RemoveRange(doc.DocumentShares);
            if (req.DepartmentIds != null)
            {
                foreach (var deptId in req.DepartmentIds)
                {
                    if (deptId == doc.DepartmentId) continue;
                    _context.DocumentShares.Add(new DocumentShare { DocumentId = doc.Id, DepartmentId = deptId, SharedBy = userId, SharedAt = DateTime.UtcNow });
                }
            }
            await _context.SaveChangesAsync();
            await LogAction(doc.Id, doc.Title, "SHARE", $"Cập nhật chia sẻ cho {req.DepartmentIds?.Count} phòng.");
            return Ok(new { Message = "Thành công" });
        }

        // --- CÁC HÀM KHÁC GIỮ NGUYÊN ---
        [HttpGet("{id}/download-link")]
        public async Task<IActionResult> GetDownloadLink(Guid id)
        {
            var doc = await _context.Documents.Include(d => d.DocumentShares).FirstOrDefaultAsync(d => d.Id == id);
            if (doc == null) return NotFound();
            if (!Guid.TryParse(_currentUserService.UserId, out var userId)) return Unauthorized();

            // Check quyền tải thì lỏng hơn: Chỉ cần cùng phòng hoặc được share (kể cả đã chuyển phòng nhưng về lại phòng cũ vẫn tải được nếu published)
            // Tuy nhiên logic dưới đây check theo phòng hiện tại của user
            var currentUser = await _context.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
            int userDeptId = currentUser?.DepartmentId ?? 0;
            bool isAdmin = User.IsInRole("Admin");

            if (!isAdmin && doc.CreatedBy != userId)
            {
                bool isSameDept = doc.DepartmentId == userDeptId;
                bool isShared = doc.DocumentShares.Any(s => s.DepartmentId == userDeptId);
                if (doc.Status != "Published" || (!isSameDept && !isShared)) return StatusCode(403);
            }
            await LogAction(doc.Id, doc.Title, "DOWNLOAD", "Tải xuống.");
            var url = await _fileStorage.GetPresignedUrlAsync(doc.MinioObjectName, true);
            return Ok(new { DownloadUrl = url });
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromForm] CreateDocumentDto request)
        {
            // Logic Create giữ nguyên (luôn lấy phòng hiện tại)
            if (request.File == null || request.File.Length == 0) return BadRequest("Lỗi file");
            if (!Guid.TryParse(_currentUserService.UserId, out var userId)) return Unauthorized();

            var currentUser = await _context.Users.FindAsync(userId);
            int deptId = currentUser?.DepartmentId ?? 0;

            if (User.IsInRole("Admin") && !string.IsNullOrEmpty(request.Department))
            {
                var dept = await _context.Departments.FirstOrDefaultAsync(d => d.Name == request.Department);
                if (dept != null) deptId = dept.Id;
            }
            if (deptId == 0) return BadRequest("Lỗi xác định phòng ban.");

            using var stream = request.File.OpenReadStream();
            var minioFileName = await _fileStorage.UploadFileAsync(stream, request.File.FileName, request.File.ContentType);
            var newDoc = new Document { Id = Guid.NewGuid(), Title = request.Title, Status = request.Status, MinioObjectName = minioFileName, DepartmentId = deptId, FolderId = request.FolderId, FileSize = request.File.Length, ContentType = request.File.ContentType, CreatedBy = userId, CreatedAt = DateTime.UtcNow };
            _context.Documents.Add(newDoc); await _context.SaveChangesAsync();
            await LogAction(newDoc.Id, newDoc.Title, "CREATE", $"File: {request.File.FileName}");
            return Ok(new { Message = "Thành công", DocId = newDoc.Id });
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            // Chỉ Admin xóa -> Giữ nguyên
            if (!User.IsInRole("Admin")) return StatusCode(403);
            var doc = await _context.Documents.FindAsync(id);
            if (doc == null) return NotFound();
            _context.Documents.Remove(doc); await _context.SaveChangesAsync();
            await LogAction(id, doc.Title, "DELETE", "Xóa vĩnh viễn.");
            return Ok(new { Message = "Đã xóa" });
        }

        [HttpPost("{id}/analyze")]
        public async Task<IActionResult> AnalyzeDocument(Guid id)
        {
            // Logic AI giữ nguyên
            var doc = await _context.Documents.FindAsync(id);
            if (doc == null) return NotFound();
            if (doc.IsAnalyzed && !string.IsNullOrEmpty(doc.Summary)) return Ok(new { Summary = doc.Summary, Cached = true });
            string summary = "";
            try
            {
                var stream = await _fileStorage.GetFileStreamAsync(doc.MinioObjectName);
                string prompt = doc.ContentType.StartsWith("image/") ? "Phân tích ảnh tóm tắt 3-5 ý." : $"Tóm tắt '{doc.Title}' 3-5 ý.";
                summary = await _aiService.AnalyzeContentAsync(stream, doc.ContentType, prompt);
            }
            catch (Exception ex) { _logger.LogError(ex, "AI Error"); summary = "Lỗi phân tích."; }
            doc.Summary = summary; doc.IsAnalyzed = true; await _context.SaveChangesAsync();
            return Ok(new { Summary = summary, Cached = false });
        }

        [HttpGet("logs")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetLogs(
    [FromQuery] int pageIndex = 1,
    [FromQuery] int pageSize = 20,
    [FromQuery] string? search = null)
        {
            var query = _context.DocumentAuditLogs.AsQueryable();

            // --- FILTER TÌM KIẾM ---
            if (!string.IsNullOrEmpty(search))
            {
                search = search.ToLower();
                query = query.Where(l => l.UserName.ToLower().Contains(search)
                                      || l.DocumentTitle.ToLower().Contains(search));
            }

            var total = await query.CountAsync();

            var logs = await query
                .OrderByDescending(l => l.Timestamp)
                .Skip((pageIndex - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return Ok(new
            {
                Data = logs,
                Meta = new
                {
                    TotalCount = total,
                    PageIndex = pageIndex,
                    PageSize = pageSize,
                    TotalPages = (int)Math.Ceiling(total / (double)pageSize)
                }
            });
        }


        private async Task LogAction(Guid docId, string title, string action, string details)
        {
            try
            {
                Guid.TryParse(_currentUserService.UserId, out var userId);
                var userName = User.Identity?.Name ?? "Unknown";
                _context.DocumentAuditLogs.Add(new DocumentAuditLog { DocumentId = docId, DocumentTitle = title, Action = action, UserId = userId, UserName = userName, Details = details, Timestamp = DateTime.UtcNow });
                await _context.SaveChangesAsync();
            }
            catch (Exception ex) { _logger.LogError(ex, "Lỗi log"); }
        }
    }
}