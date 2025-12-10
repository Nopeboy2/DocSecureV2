using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Threading.Tasks;

namespace DocSecureV2.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize] // Yêu cầu đăng nhập cho toàn bộ Controller
    public class DepartmentsController : ControllerBase
    {
        private readonly AppDbContext _context;

        public DepartmentsController(AppDbContext context)
        {
            _context = context;
        }

        // GET: api/departments
        // Mọi user đã đăng nhập đều gọi được hàm này -> Để đổ dữ liệu vào Dropdown
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var depts = await _context.Departments.ToListAsync();
            return Ok(depts);
        }

        // ============================================================
        // CÁC HÀM QUẢN TRỊ (CHỈ ADMIN)
        // ============================================================

        // POST: api/departments
        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Create([FromBody] Department dept)
        {
            if (string.IsNullOrWhiteSpace(dept.Name))
                return BadRequest("Tên phòng ban không được để trống.");

            if (await _context.Departments.AnyAsync(d => d.Name == dept.Name))
                return BadRequest("Tên phòng ban đã tồn tại.");

            _context.Departments.Add(dept);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Thêm thành công", Dept = dept });
        }

        // PUT: api/departments/{id}
        [HttpPut("{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Update(int id, [FromBody] Department dept)
        {
            if (id != dept.Id && dept.Id != 0) return BadRequest("ID không khớp.");

            var existing = await _context.Departments.FindAsync(id);
            if (existing == null) return NotFound("Phòng ban không tồn tại.");

            existing.Name = dept.Name;

            // Đã bỏ comment để lưu mô tả (Yêu cầu Entity Department đã có cột Description)
           // existing.Description = dept.Description;

            await _context.SaveChangesAsync();
            return Ok(new { Message = "Cập nhật thành công" });
        }

        // DELETE: api/departments/{id}
        [HttpDelete("{id}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(int id)
        {
            var dept = await _context.Departments.FindAsync(id);
            if (dept == null) return NotFound("Phòng ban không tồn tại.");

            // Kiểm tra ràng buộc trước khi xóa
            var hasUsers = await _context.Users.AnyAsync(u => u.DepartmentId == id);
            if (hasUsers) return BadRequest("Không thể xóa: Đang có nhân viên thuộc phòng ban này.");

            var hasDocs = await _context.Documents.AnyAsync(d => d.DepartmentId == id);
            if (hasDocs) return BadRequest("Không thể xóa: Đang có văn bản thuộc phòng ban này.");

            _context.Departments.Remove(dept);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Đã xóa phòng ban thành công." });
        }
    }
}