using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;
using System.Text;
using System.Threading.Tasks;

namespace DocSecureV2.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class DepartmentsController : ControllerBase
    {
        private readonly AppDbContext _context;

        public DepartmentsController(AppDbContext context)
        {
            _context = context;
        }

        // GET: api/departments
        [HttpGet]
        [AllowAnonymous] // <--- THÊM DÒNG NÀY (QUAN TRỌNG NHẤT)
        // Dòng này cho phép trang Đăng ký (chưa login) vẫn tải được danh sách phòng ban
        public async Task<IActionResult> GetAll()
        {
            var depts = await _context.Departments.ToListAsync();
            return Ok(depts);
        }

        // POST: api/departments (Thêm mới)
        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Create([FromBody] Department dept)
        {
            if (string.IsNullOrWhiteSpace(dept.Name))
                return BadRequest("Tên phòng ban không được để trống.");

            // Kiểm tra trùng tên
            if (await _context.Departments.AnyAsync(d => d.Name == dept.Name))
                return BadRequest("Tên phòng ban đã tồn tại.");

            // --- LOGIC TỰ ĐỘNG SINH MÃ (FIX LỖI DUPLICATE KEY) ---
            if (string.IsNullOrEmpty(dept.Code))
            {
                // Chuyển tên thành mã: "Phòng Kế Toán" -> "PHONG_KE_TOAN"
                dept.Code = GenerateSlug(dept.Name);
            }

            // Kiểm tra nếu Mã vừa sinh đã tồn tại thì thêm số ngẫu nhiên để tránh trùng
            while (await _context.Departments.AnyAsync(d => d.Code == dept.Code))
            {
                dept.Code += "_" + new Random().Next(10, 99);
            }
            // ----------------------------------------------------

            _context.Departments.Add(dept);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Thêm thành công", Dept = dept });
        }

        // PUT: api/departments/{id} (Cập nhật)
        [HttpPut("{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Update(int id, [FromBody] Department dept)
        {
            if (id != dept.Id && dept.Id != 0) return BadRequest("ID không khớp.");

            var existing = await _context.Departments.FindAsync(id);
            if (existing == null) return NotFound("Phòng ban không tồn tại.");

            existing.Name = dept.Name;
            existing.Description = dept.Description;

            // Lưu ý: Không cập nhật Code ở đây để giữ ổn định hệ thống

            await _context.SaveChangesAsync();
            return Ok(new { Message = "Cập nhật thành công" });
        }

        // DELETE: api/departments/{id} (Xóa)
        [HttpDelete("{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(int id)
        {
            var dept = await _context.Departments.FindAsync(id);
            if (dept == null) return NotFound("Phòng ban không tồn tại.");

            // Kiểm tra ràng buộc
            var hasUsers = await _context.Users.AnyAsync(u => u.DepartmentId == id);
            if (hasUsers) return BadRequest("Không thể xóa: Đang có nhân viên thuộc phòng ban này.");

            var hasDocs = await _context.Documents.AnyAsync(d => d.DepartmentId == id);
            if (hasDocs) return BadRequest("Không thể xóa: Đang có văn bản thuộc phòng ban này.");

            _context.Departments.Remove(dept);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Đã xóa phòng ban thành công." });
        }

        // --- HÀM HỖ TRỢ SINH MÃ ---
        private string GenerateSlug(string phrase)
        {
            if (string.IsNullOrEmpty(phrase)) return "DEPT_" + Guid.NewGuid().ToString().Substring(0, 4);

            string str = phrase.RemoveDiacritics().ToUpper(); // Bỏ dấu tiếng Việt & Viết hoa
            // Thay khoảng trắng và ký tự lạ bằng gạch dưới
            str = Regex.Replace(str, @"[^A-Z0-9\s-]", "");
            str = Regex.Replace(str, @"\s+", "_").Trim();

            // Cắt ngắn nếu quá dài (DB giới hạn 20 ký tự)
            if (str.Length > 15) str = str.Substring(0, 15);

            return str;
        }
    }

    // Extension method để bỏ dấu tiếng Việt
    public static class StringExtensions
    {
        public static string RemoveDiacritics(this string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return text;

            string normalizedString = text.Normalize(NormalizationForm.FormD);
            StringBuilder stringBuilder = new StringBuilder();

            foreach (var c in normalizedString)
            {
                var unicodeCategory = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
                if (unicodeCategory != System.Globalization.UnicodeCategory.NonSpacingMark)
                {
                    stringBuilder.Append(c);
                }
            }

            return stringBuilder.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}