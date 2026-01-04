using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;
using System.Text;
using System.Threading.Tasks;
using System;
using System.Linq;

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

        // GET: api/departments?page=1&pageSize=10&search=keyword
        [HttpGet]
        [AllowAnonymous]
        public async Task<IActionResult> GetAll([FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 10)
        {
            // 1. Kiểm tra tham số đầu vào
            if (page < 1) page = 1;
            if (pageSize < 1 || pageSize > 100) pageSize = 10; // Giới hạn max 100 để tránh tải quá nặng

            var query = _context.Departments.AsQueryable();

            // 2. Logic TÌM KIẾM (Search)
            if (!string.IsNullOrEmpty(search))
            {
                search = search.ToLower().Trim();
                query = query.Where(d => d.Name.ToLower().Contains(search)
                                      || d.Code.ToLower().Contains(search));
            }

            // 3. Đếm tổng số bản ghi (Quan trọng để tính TotalPages)
            int totalRecords = await query.CountAsync();

            // 4. Truy vấn dữ liệu phân trang
            var data = await query
                .OrderByDescending(d => d.Id) // Sắp xếp mới nhất lên đầu
                .Skip((page - 1) * pageSize)  // Bỏ qua các bản ghi trang trước
                .Take(pageSize)               // Lấy số lượng bản ghi của trang hiện tại
                .ToListAsync();

            // 5. Tính tổng số trang
            int totalPages = (int)Math.Ceiling((double)totalRecords / pageSize);

            // 6. Trả về kết quả chuẩn
            return Ok(new
            {
                Data = data,                // Danh sách phòng ban
                TotalRecords = totalRecords, // Tổng số dòng tìm thấy
                TotalPages = totalPages,     // Tổng số trang
                PageCurrent = page,          // Trang hiện tại
                PageSize = pageSize          // Kích thước trang
            });
        }

        // POST: api/departments (Thêm mới)
        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Create([FromBody] Department dept)
        {
            if (string.IsNullOrWhiteSpace(dept.Name))
                return BadRequest("Tên phòng ban không được để trống.");

            if (await _context.Departments.AnyAsync(d => d.Name == dept.Name))
                return BadRequest("Tên phòng ban đã tồn tại.");

            // --- LOGIC TỰ ĐỘNG SINH MÃ ---
            if (string.IsNullOrEmpty(dept.Code))
            {
                dept.Code = GenerateSlug(dept.Name);
            }

            // Xử lý trùng mã (thêm suffix số ngẫu nhiên)
            while (await _context.Departments.AnyAsync(d => d.Code == dept.Code))
            {
                dept.Code += "_" + new Random().Next(10, 99);
            }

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

            // Kiểm tra trùng tên (nếu tên thay đổi)
            if (existing.Name != dept.Name && await _context.Departments.AnyAsync(d => d.Name == dept.Name))
                return BadRequest("Tên phòng ban đã tồn tại.");

            existing.Name = dept.Name;
            existing.Description = dept.Description;
            // Không cập nhật Code để giữ ổn định hệ thống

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

            string str = phrase.RemoveDiacritics().ToUpper();
            str = Regex.Replace(str, @"[^A-Z0-9\s-]", "");
            str = Regex.Replace(str, @"\s+", "_").Trim();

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