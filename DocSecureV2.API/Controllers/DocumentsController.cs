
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
using Microsoft.Extensions.Caching.Distributed;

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
        private readonly IDistributedCache _cache;
        
        // Cache configuration constants
        private const string CacheKeyPrefix = "doc:summary:";
        private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(1);

        public DocumentsController(
            AppDbContext context,
            ICurrentUserService currentUserService,
            IFileStorageService fileStorage,
            ILogger<DocumentsController> logger,
            IAiService aiService,
            IDistributedCache cache)
        {
            _context = context;
            _currentUserService = currentUserService;
            _fileStorage = fileStorage;
            _logger = logger;
            _aiService = aiService;
            _cache = cache;
        }
        
        // Helper method to generate cache key for document summary
        private string GetSummaryCacheKey(Guid documentId) => $"{CacheKeyPrefix}{documentId}";

        // ================== GET TẤT CẢ DOCUMENTS (KHÔNG HIỂN THỊ XÓA MỀM) ==================
        [HttpGet]
        public async Task<IActionResult> GetAll(
    [FromQuery] string? search,
    [FromQuery] int? folderId,
    [FromQuery] DateTime? fromDate,
    [FromQuery] DateTime? toDate,
    [FromQuery] bool showDeleted = false,
    [FromQuery] int pageIndex = 1,
    [FromQuery] int pageSize = 10)
        {
            try
            {
                // ================== KIỂM TRA QUYỀN ==================
                if (showDeleted && !User.IsInRole("Admin"))
                    return Forbid();

                var query = _context.Documents
                    .Include(d => d.Department)
                    .Include(d => d.Folder)
                    .Include(d => d.DocumentShares)
                    .AsQueryable();

                // ================== LỌC XÓA MỀM ==================
                query = showDeleted ? query.Where(d => d.IsDeleted) : query.Where(d => !d.IsDeleted);

                // ================== PHÂN QUYỀN XEM ==================
                if (!User.IsInRole("Admin") && !showDeleted)
                {
                    var userIdStr = _currentUserService.UserId;
                    if (Guid.TryParse(userIdStr, out var userId))
                    {
                        var currentUser = await _context.Users.AsNoTracking()
                            .FirstOrDefaultAsync(u => u.Id == userId);
                        var currentDeptId = currentUser?.DepartmentId ?? 0;

                        query = query.Where(d =>
                            d.CreatedBy == userId ||
                            (d.Status == "Published" &&
                             (d.DepartmentId == currentDeptId || d.DocumentShares.Any(s => s.DepartmentId == currentDeptId)))
                        );
                    }
                    else
                    {
                        return Ok(new { Data = new List<object>(), Meta = new { TotalCount = 0 } });
                    }
                }

                // ================== LỌC THEO SEARCH/FOLDER/DATE ==================
                if (!string.IsNullOrEmpty(search))
                    query = query.Where(d => d.Title.ToLower().Contains(search.ToLower()));

                if (folderId.HasValue && folderId.Value > 0)
                    query = query.Where(d => d.FolderId == folderId.Value);

                if (fromDate.HasValue)
                    query = query.Where(d => d.CreatedAt >= DateTime.SpecifyKind(fromDate.Value.Date, DateTimeKind.Utc));

                if (toDate.HasValue)
                    query = query.Where(d => d.CreatedAt <= DateTime.SpecifyKind(toDate.Value.Date.AddDays(1), DateTimeKind.Utc));

                // ================== PHÂN TRANG ==================
                var totalCount = await query.CountAsync();
                var docs = await query.OrderByDescending(d => d.CreatedAt)
                    .Skip((pageIndex - 1) * pageSize)
                    .Take(pageSize)
                    .ToListAsync();

                // ================== CHUẨN BỊ KẾT QUẢ ==================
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
                        DepartmentId = doc.DepartmentId,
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
                        IsAnalyzed = doc.IsAnalyzed,
                        IsDeleted = doc.IsDeleted
                    });
                }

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
            catch (Exception ex)
            {
                _logger.LogError(ex, "GetAll Error");
                return StatusCode(500, "Lỗi server.");
            }
        }


        // ================== CREATE DOCUMENT ==================
        [HttpPost]
        public async Task<IActionResult> Create([FromForm] CreateDocumentDto request)
        {
            if (request.File == null || request.File.Length == 0)
                return BadRequest("Lỗi file");

            if (!Guid.TryParse(_currentUserService.UserId, out var userId))
                return Unauthorized();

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
            await LogAction(newDoc.Id, newDoc.Title, "CREATE", $"File: {request.File.FileName}");

            return Ok(new { Message = "Thành công", DocId = newDoc.Id });
        }

        // ================== UPDATE DOCUMENT ==================
        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateDocumentDto request)
        {
            if (id != request.Id) return BadRequest("ID không khớp");
            var doc = await _context.Documents.FindAsync(id);
            if (doc == null) return NotFound();

            if (!Guid.TryParse(_currentUserService.UserId, out var userId))
                return Unauthorized();

            var currentUser = await _context.Users.FindAsync(userId);
            int userCurrentDeptId = currentUser?.DepartmentId ?? 0;
            bool isAdmin = User.IsInRole("Admin");

            if (!isAdmin)
            {
                if (doc.CreatedBy != userId)
                    return StatusCode(403, "Bạn không có quyền sửa văn bản này.");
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

            // Invalidate cache when document is updated
            await _cache.RemoveAsync(GetSummaryCacheKey(id));

            return Ok(new { Message = "Cập nhật thành công" });
        }

        // ================== SHARE DOCUMENT ==================
        [HttpPost("share")]
        public async Task<IActionResult> ShareDocument([FromBody] ShareDocumentDto req)
        {
            var doc = await _context.Documents.Include(d => d.DocumentShares)
                .FirstOrDefaultAsync(d => d.Id == req.DocumentId);
            if (doc == null) return NotFound();

            if (!Guid.TryParse(_currentUserService.UserId, out var userId)) return Unauthorized();

            var currentUser = await _context.Users.FindAsync(userId);
            int userCurrentDeptId = currentUser?.DepartmentId ?? 0;
            bool isAdmin = User.IsInRole("Admin");

            if (!isAdmin)
            {
                if (doc.CreatedBy != userId)
                    return StatusCode(403, "Bạn không có quyền chia sẻ văn bản này.");
                if (doc.DepartmentId != userCurrentDeptId)
                    return StatusCode(403, "Bạn đã chuyển phòng ban. Quyền chia sẻ tài liệu phòng ban cũ đã bị thu hồi.");
            }

            _context.DocumentShares.RemoveRange(doc.DocumentShares);
            if (req.DepartmentIds != null)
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
            await LogAction(doc.Id, doc.Title, "SHARE", $"Cập nhật chia sẻ cho {req.DepartmentIds?.Count} phòng.");

            return Ok(new { Message = "Thành công" });
        }

        // ================== DOWNLOAD LINK ==================
        [HttpGet("{id}/download-link")]
        public async Task<IActionResult> GetDownloadLink(Guid id)
        {
            var doc = await _context.Documents.Include(d => d.DocumentShares)
                .FirstOrDefaultAsync(d => d.Id == id);
            if (doc == null) return NotFound();

            if (doc.IsDeleted)
                return Forbid("Tài liệu đã bị xóa.");

            if (!Guid.TryParse(_currentUserService.UserId, out var userId))
                return Unauthorized();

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


        // ================== SOFT DELETE & FORCE DELETE ==================
        [HttpDelete("{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(Guid id, [FromQuery] bool force = false)
        {
            var doc = await _context.Documents.FindAsync(id);
            if (doc == null) return NotFound();

            if (!force)
            {
                if (doc.IsDeleted)
                    return BadRequest("Tài liệu đã được xóa mềm. Sử dụng force=true để xóa hẳn.");

                doc.IsDeleted = true;
                doc.DeletedAt = DateTime.UtcNow;
                _context.Documents.Update(doc);
                await _context.SaveChangesAsync();

                await LogAction(id, doc.Title, "DELETE_SOFT", "Xóa mềm. Cần admin xác nhận xóa vĩnh viễn.");
                
                // Invalidate cache when document is soft deleted
                await _cache.RemoveAsync(GetSummaryCacheKey(id));
                
                return Ok(new { Message = "✅ Tài liệu đã bị xóa mềm. Sử dụng force=true để xóa vĩnh viễn." });
            }

            // Force delete
            _context.Documents.Remove(doc);
            await _context.SaveChangesAsync();
            await LogAction(id, doc.Title, "DELETE_HARD", "Xóa vĩnh viễn.");
            
            // Invalidate cache when document is permanently deleted
            await _cache.RemoveAsync(GetSummaryCacheKey(id));
            
            return Ok(new { Message = "✅ Tài liệu đã bị xóa vĩnh viễn." });
        }

        // ================== VIEW SOFT-DELETED DOCUMENTS (ADMIN) ==================
        [HttpGet("deleted")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetDeletedDocuments(
            [FromQuery] int pageIndex = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] string? search = null)
        {
            var query = _context.Documents
                .Include(d => d.Department)
                .Include(d => d.Folder)
                .Include(d => d.DocumentShares)
                .Where(d => d.IsDeleted)
                .AsQueryable();

            if (!string.IsNullOrEmpty(search))
                query = query.Where(d => d.Title.ToLower().Contains(search.ToLower()));

            var totalCount = await query.CountAsync();

            var docs = await query.OrderByDescending(d => d.DeletedAt)
                .Skip((pageIndex - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            var result = docs.Select(doc => new
            {
                doc.Id,
                doc.Title,
                doc.Status,
                Department = doc.Department?.Name ?? "Chưa phân loại",
                FolderName = doc.Folder?.Name ?? "Chưa phân loại",
                DeletedAt = doc.DeletedAt?.AddHours(7).ToString("dd/MM/yyyy HH:mm:ss") ?? "",
                doc.MinioObjectName,
                doc.FileSize,
                doc.ContentType,
                doc.CreatedBy,
            });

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

        // ================== RESTORE SOFT-DELETED DOCUMENT (ADMIN) ==================
        [HttpPost("{id}/restore")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> RestoreSoftDeleted(Guid id)
        {
            var doc = await _context.Documents.FindAsync(id);
            if (doc == null || !doc.IsDeleted)
                return BadRequest("Tài liệu không tồn tại hoặc không bị xóa mềm");

            doc.IsDeleted = false;
            doc.DeletedAt = null;
            _context.Documents.Update(doc);
            await _context.SaveChangesAsync();

            await LogAction(doc.Id, doc.Title, "RESTORE_SOFT", "Phục hồi tài liệu đã xóa mềm");
            
            // Invalidate cache when document is restored
            await _cache.RemoveAsync(GetSummaryCacheKey(id));
            
            return Ok(new { Message = "✅ Tài liệu đã được phục hồi" });
        }

        // ================== AI ANALYZE DOCUMENT ==================
        [HttpPost("{id}/analyze")]
        public async Task<IActionResult> AnalyzeDocument(Guid id)
        {
            // Check cache first
            var cacheKey = GetSummaryCacheKey(id);
            var cached = await _cache.GetStringAsync(cacheKey);
            if (!string.IsNullOrEmpty(cached))
                return Ok(new { Summary = cached, Cached = true });

            var doc = await _context.Documents.FindAsync(id);
            if (doc == null) return NotFound();
            
            // If already analyzed and in DB, save to cache and return
            if (doc.IsAnalyzed && !string.IsNullOrEmpty(doc.Summary))
            {
                // Save to cache for future requests
                await _cache.SetStringAsync(cacheKey, doc.Summary, new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = CacheDuration
                });
                return Ok(new { Summary = doc.Summary, Cached = false });
            }

            // If not analyzed, call AI service
            string summary = "";
            try
            {
                var stream = await _fileStorage.GetFileStreamAsync(doc.MinioObjectName);
                string prompt = doc.ContentType.StartsWith("image/") ?
                    "Phân tích ảnh tóm tắt 3-5 ý." :
                    $"Tóm tắt '{doc.Title}' 3-5 ý.";
                summary = await _aiService.AnalyzeContentAsync(stream, doc.ContentType, prompt);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "AI Error");
                summary = "Lỗi phân tích.";
            }

            // Save to database
            doc.Summary = summary;
            doc.IsAnalyzed = true;
            await _context.SaveChangesAsync();

            // Save to cache
            await _cache.SetStringAsync(cacheKey, summary, new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = CacheDuration
            });

            return Ok(new { Summary = summary, Cached = false });
        }

        // ================== LOGS ==================
        [HttpGet("logs")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetLogs([FromQuery] int pageIndex = 1,
                                                 [FromQuery] int pageSize = 20,
                                                 [FromQuery] string? search = null)
        {
            var query = _context.DocumentAuditLogs.AsQueryable();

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

        // ================== LOG HELPER ==================
        private async Task LogAction(Guid docId, string title, string action, string details)
        {
            try
            {
                Guid.TryParse(_currentUserService.UserId, out var userId);
                var userName = User.Identity?.Name ?? "Unknown";
                _context.DocumentAuditLogs.Add(new DocumentAuditLog
                {
                    DocumentId = docId,
                    DocumentTitle = title,
                    Action = action,
                    UserId = userId,
                    UserName = userName,
                    Details = details,
                    Timestamp = DateTime.UtcNow
                });
                await _context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi log");
            }
        }
    }
}
