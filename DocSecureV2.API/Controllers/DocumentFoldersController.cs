using DocSecureV2.Application.Interfaces;
using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;
using System.Text;
using System.Globalization;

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

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var folders = await _context.DocumentFolders
                .Include(f => f.Creator)
                .Include(f => f.Department)
                .OrderByDescending(f => f.CreatedAt)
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
            return Ok(folders);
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

            // --- FIX LỖI 23503 (FK) TẠI ĐÂY ---
            int deptId = 0;
            if (int.TryParse(deptIdStr, out int parsedId))
            {
                // Kiểm tra ID này có thật trong DB không?
                if (await _context.Departments.AnyAsync(d => d.Id == parsedId))
                {
                    deptId = parsedId;
                }
            }

            // Nếu ID trong token không hợp lệ (do reset DB), lấy phòng ban đầu tiên làm mặc định
            if (deptId == 0)
            {
                var firstDept = await _context.Departments.FirstOrDefaultAsync();
                if (firstDept != null) deptId = firstDept.Id;
                else return BadRequest("Lỗi hệ thống: Chưa có phòng ban nào. Vui lòng liên hệ Admin tạo phòng ban.");
            }

            folder.DepartmentId = deptId;
            // ----------------------------------

            folder.CreatedAt = DateTime.UtcNow.AddHours(7);

            _context.DocumentFolders.Add(folder);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Tạo thành công", Folder = folder });
        }

        // ... (Giữ nguyên các hàm Update, Delete, Helper bên dưới không đổi) ...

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