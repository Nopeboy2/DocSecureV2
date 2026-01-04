using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;
using System.Text;
using System.Globalization;
using DocSecureV2.Application.Interfaces;

namespace DocSecureV2.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class DocumentFoldersController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public DocumentFoldersController(AppDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        // GET: api/DocumentFolders?page=1&pageSize=10&search=...
        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 10)
        {
            // 1. Kiểm tra tham số
            if (page < 1) page = 1;
            if (pageSize < 1 || pageSize > 100) pageSize = 10;

            var query = _context.DocumentFolders
                .Include(f => f.Creator)
                .Include(f => f.Department)
                .AsQueryable();

            // 2. Tìm kiếm (Theo tên hoặc mã)
            if (!string.IsNullOrEmpty(search))
            {
                search = search.ToLower().Trim();
                query = query.Where(f => f.Name.ToLower().Contains(search)
                                      || f.Code.ToLower().Contains(search));
            }

            // 3. Đếm tổng số bản ghi (Quan trọng cho phân trang)
            int totalRecords = await query.CountAsync();

            // 4. Lấy dữ liệu phân trang
            var data = await query
                .OrderByDescending(f => f.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(f => new
                {
                    f.Id,
                    f.Name,
                    f.Code,
                    f.Description,
                    f.CreatedAt,
                    f.CreatedBy,
                    CreatorName = f.Creator != null ? f.Creator.FullName : "Hệ thống",
                    DepartmentName = f.Department != null ? f.Department.Name : "Chung"
                })
                .ToListAsync();

            // 5. Tính tổng số trang
            int totalPages = (int)Math.Ceiling((double)totalRecords / pageSize);

            // 6. Trả về cấu trúc chuẩn { Data, Meta }
            return Ok(new
            {
                Data = data,
                Meta = new
                {
                    TotalRecords = totalRecords,
                    TotalPages = totalPages,
                    PageCurrent = page,
                    PageSize = pageSize
                }
            });
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] DocumentFolder folder)
        {
            if (string.IsNullOrWhiteSpace(folder.Name)) return BadRequest("Tên kho trống.");
            if (await _context.DocumentFolders.AnyAsync(f => f.Name == folder.Name)) return BadRequest("Tên đã tồn tại.");

            if (string.IsNullOrEmpty(folder.Code)) folder.Code = GenerateSlug(folder.Name);
            while (await _context.DocumentFolders.AnyAsync(f => f.Code == folder.Code))
                folder.Code += "_" + new Random().Next(10, 99);

            var uidStr = _currentUser.UserId;
            var deptIdStr = _currentUser.DepartmentId;

            if (string.IsNullOrEmpty(uidStr)) return Unauthorized("Không xác định được User. Vui lòng đăng nhập lại.");

            folder.CreatedBy = Guid.Parse(uidStr);

            // --- FIX LỖI 23503 (FK) ---
            int deptId = 0;
            if (int.TryParse(deptIdStr, out int parsedId))
            {
                if (await _context.Departments.AnyAsync(d => d.Id == parsedId))
                {
                    deptId = parsedId;
                }
            }

            // Fallback nếu không tìm thấy phòng ban
            if (deptId == 0)
            {
                var firstDept = await _context.Departments.FirstOrDefaultAsync();
                if (firstDept != null) deptId = firstDept.Id;
                else return BadRequest("Lỗi hệ thống: Chưa có phòng ban nào. Vui lòng liên hệ Admin tạo phòng ban.");
            }

            folder.DepartmentId = deptId;
            folder.CreatedAt = DateTime.UtcNow.AddHours(7);

            _context.DocumentFolders.Add(folder);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Tạo thành công", Folder = folder });
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(int id, [FromBody] DocumentFolder req)
        {
            if (id != req.Id && req.Id != 0) return BadRequest("ID không khớp.");
            var existing = await _context.DocumentFolders.FindAsync(id);
            if (existing == null) return NotFound("Kho không tồn tại.");

            var currentUserId = Guid.Parse(_currentUser.UserId);
            bool isAdmin = User.IsInRole("Admin");
            bool isOwner = existing.CreatedBy == currentUserId;

            if (!isAdmin && !isOwner)
                return StatusCode(403, "Bạn không có quyền sửa kho tài liệu của người khác.");

            // Ghi log thay đổi
            var changes = new StringBuilder();
            if (existing.Name != req.Name) changes.Append($"Name: '{existing.Name}'->'{req.Name}'; ");
            if (existing.Description != req.Description) changes.Append($"Desc updated; ");

            if (changes.Length > 0)
            {
                _context.FolderAuditLogs.Add(new FolderAuditLog
                {
                    FolderId = existing.Id,
                    Action = "UPDATE",
                    OldValues = $"Name={existing.Name}",
                    NewValues = $"Name={req.Name}",
                    ChangedBy = currentUserId,
                    ChangedAt = DateTime.UtcNow
                });
            }

            existing.Name = req.Name;
            existing.Description = req.Description;
            await _context.SaveChangesAsync();
            return Ok(new { Message = "Cập nhật thành công" });
        }

        [HttpDelete("{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(int id)
        {
            var folder = await _context.DocumentFolders.FindAsync(id);
            if (folder == null) return NotFound();

            if (await _context.Documents.AnyAsync(d => d.FolderId == id))
                return BadRequest("Không thể xóa: Kho đang chứa tài liệu.");

            _context.DocumentFolders.Remove(folder);
            await _context.SaveChangesAsync();
            return Ok(new { Message = "Đã xóa" });
        }

        // --- HELPERS ---
        private string GenerateSlug(string phrase)
        {
            if (string.IsNullOrEmpty(phrase)) return "FOLDER_" + Guid.NewGuid().ToString().Substring(0, 4);
            string str = RemoveDiacritics(phrase).ToUpper();
            str = Regex.Replace(str, @"[^A-Z0-9\s-]", "");
            str = Regex.Replace(str, @"\s+", "_").Trim();
            return str.Length > 20 ? str.Substring(0, 20) : str;
        }

        private string RemoveDiacritics(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return text;
            string normalizedString = text.Normalize(NormalizationForm.FormD);
            StringBuilder stringBuilder = new StringBuilder();
            foreach (var c in normalizedString)
            {
                var unicodeCategory = CharUnicodeInfo.GetUnicodeCategory(c);
                if (unicodeCategory != UnicodeCategory.NonSpacingMark) stringBuilder.Append(c);
            }
            return stringBuilder.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}