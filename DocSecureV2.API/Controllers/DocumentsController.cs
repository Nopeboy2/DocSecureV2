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
using Microsoft.Extensions.Logging; // Thêm namespace này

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
        private readonly ILogger<DocumentsController> _logger; // Logger chuẩn

        public DocumentsController(
            AppDbContext context,
            ICurrentUserService currentUserService,
            IFileStorageService fileStorage,
            ILogger<DocumentsController> logger) // Inject Logger
        {
            _context = context;
            _currentUserService = currentUserService;
            _fileStorage = fileStorage;
            _logger = logger;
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
                    query = query.Where(d => d.Title.ToLower().Contains(search.ToLower()));

                if (folderId.HasValue && folderId.Value > 0)
                    query = query.Where(d => d.FolderId == folderId.Value);

                if (fromDate.HasValue)
                    query = query.Where(d => d.CreatedAt >= DateTime.SpecifyKind(fromDate.Value.Date, DateTimeKind.Utc));

                if (toDate.HasValue)
                    query = query.Where(d => d.CreatedAt <= DateTime.SpecifyKind(toDate.Value.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc));

                // 4. PHÂN TRANG
                var totalCount = await query.CountAsync();
                var docs = await query
                    .OrderByDescending(d => d.CreatedAt)
                    .Skip((pageIndex - 1) * pageSize)
                    .Take(pageSize)
                    .ToListAsync();

                var result = new List<object>();
                foreach (var doc in docs)
                {
                    // Lấy link preview (không cần log chi tiết ở đây để tránh spam log)
                    string previewUrl = "";
                    try
                    {
                        previewUrl = await _fileStorage.GetPresignedUrlAsync(doc.MinioObjectName, false);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError($"Lỗi lấy link preview cho file {doc.MinioObjectName}: {ex.Message}");
                    }

                    var dateStr = doc.CreatedAt.AddHours(7).ToString("dd/MM/yyyy");

                    result.Add(new
                    {
                        doc.Id,
                        doc.Title,
                        doc.Status,
                        Department = doc.Department?.Name ?? "Chưa phân loại",
                        FolderName = doc.Folder?.Name ?? "Chưa phân loại",
                        FolderCode = doc.Folder?.Code ?? "",
                        FolderId = doc.FolderId,
                        DownloadUrl = "",
                        PreviewUrl = previewUrl,
                        CreatedDateStr = dateStr,
                        doc.MinioObjectName,
                        Size = doc.FileSize,
                        CreatedBy = doc.CreatedBy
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
                _logger.LogError(ex, "Lỗi tại API GetAll Documents");
                return StatusCode(500, "Lỗi server khi tải danh sách.");
            }
        }

        // --- API DOWNLOAD & GHI LOG (CỰC KỲ CHI TIẾT) ---
        [HttpGet("{id}/download-link")]
        public async Task<IActionResult> GetDownloadLink(Guid id)
        {
            _logger.LogWarning($"---> [DOWNLOAD START] Yêu cầu tải file ID: {id}");

            try
            {
                // 1. Tìm văn bản
                var doc = await _context.Documents.FindAsync(id);
                if (doc == null)
                {
                    _logger.LogError($"---> [DOWNLOAD FAIL] Không tìm thấy văn bản ID: {id} trong Database.");
                    return NotFound("Văn bản không tồn tại");
                }
                _logger.LogInformation($"---> Tìm thấy văn bản: {doc.Title}, MinioFile: {doc.MinioObjectName}");

                // 2. Xác định User
                if (!Guid.TryParse(_currentUserService.UserId, out var userId))
                {
                    _logger.LogError("---> [DOWNLOAD FAIL] Token không chứa UserId hợp lệ.");
                    return Unauthorized("Vui lòng đăng nhập lại.");
                }

                // 3. Kiểm tra Quyền
                int userDeptId = 0;
                int.TryParse(_currentUserService.DepartmentId, out userDeptId);
                bool isAdmin = User.IsInRole("Admin");

                _logger.LogInformation($"---> Kiểm tra quyền: User={userId}, RoleAdmin={isAdmin}, Dept={userDeptId}");
                _logger.LogInformation($"---> Thông tin Doc: Creator={doc.CreatedBy}, Dept={doc.DepartmentId}, Status={doc.Status}");

                if (!isAdmin && doc.CreatedBy != userId)
                {
                    if (doc.DepartmentId != userDeptId || doc.Status != "Published")
                    {
                        _logger.LogWarning("---> [DOWNLOAD DENIED] Từ chối quyền truy cập.");
                        return StatusCode(403, "Bạn không có quyền tải văn bản này.");
                    }
                }

                // 4. Lấy link từ MinIO (Điểm nghi ngờ lỗi)
                string downloadUrl = "";
                try
                {
                    _logger.LogInformation("---> Đang gọi MinIO lấy Presigned URL...");
                    downloadUrl = await _fileStorage.GetPresignedUrlAsync(doc.MinioObjectName, true);

                    if (string.IsNullOrEmpty(downloadUrl))
                    {
                        throw new Exception("MinIO trả về link rỗng.");
                    }
                    _logger.LogInformation($"---> MinIO trả về URL (Cắt ngắn): {downloadUrl.Substring(0, 50)}...");
                }
                catch (Exception minioEx)
                {
                    _logger.LogError(minioEx, $"---> [MINIO ERROR] Lỗi khi giao tiếp với MinIO server. Tên file: {doc.MinioObjectName}");
                    return StatusCode(500, "Lỗi hệ thống lưu trữ file. Vui lòng liên hệ Admin.");
                }

                // 5. Ghi Log Audit
                await LogAction(doc.Id, doc.Title, "DOWNLOAD", "Người dùng tải xuống tài liệu.");

                _logger.LogWarning("---> [DOWNLOAD SUCCESS] Trả về link thành công.");
                return Ok(new { DownloadUrl = downloadUrl });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "---> [SYSTEM ERROR] Lỗi không xác định tại API Download.");
                return StatusCode(500, "Lỗi server nội bộ.");
            }
        }
        // -----------------------------

        // POST: api/documents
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
            if (deptId == 0 && !int.TryParse(_currentUserService.DepartmentId, out deptId))
                return BadRequest("Không thể xác định phòng ban.");

            using var stream = request.File.OpenReadStream();
            var minioFileName = await _fileStorage.UploadFileAsync(stream, request.File.FileName, request.File.ContentType);

            if (!Guid.TryParse(_currentUserService.UserId, out var userId)) return Unauthorized();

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

            await LogAction(newDoc.Id, newDoc.Title, "CREATE", $"Tạo mới. File: {request.File.FileName} ({newDoc.FileSize} bytes)");

            return Ok(new { Message = "Thành công", DocId = newDoc.Id });
        }

        // PUT: api/documents/{id}
        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateDocumentDto request)
        {
            if (id != request.Id) return BadRequest("ID không khớp");
            var doc = await _context.Documents.FindAsync(id);
            if (doc == null) return NotFound();

            var userId = Guid.Parse(_currentUserService.UserId!);
            if (!User.IsInRole("Admin") && doc.CreatedBy != userId) return StatusCode(403, "Không có quyền.");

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

            await LogAction(doc.Id, doc.Title, "UPDATE", $"Cập nhật: '{oldTitle}' -> '{request.Title}'.");

            return Ok(new { Message = "Cập nhật thành công" });
        }

        // DELETE: api/documents/{id}
        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            if (!User.IsInRole("Admin")) return StatusCode(403, "Chỉ Admin mới được xóa.");
            var doc = await _context.Documents.FindAsync(id);
            if (doc == null) return NotFound();

            var title = doc.Title;
            _context.Documents.Remove(doc);
            await _context.SaveChangesAsync();

            await LogAction(id, title, "DELETE", "Xóa vĩnh viễn văn bản.");

            return Ok(new { Message = "Đã xóa" });
        }

        private async Task LogAction(Guid docId, string docTitle, string action, string details)
        {
            try
            {
                Guid.TryParse(_currentUserService.UserId, out var userId);
                var userName = User.Identity?.Name ?? "Unknown";

                var log = new DocumentAuditLog
                {
                    DocumentId = docId,
                    DocumentTitle = docTitle,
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