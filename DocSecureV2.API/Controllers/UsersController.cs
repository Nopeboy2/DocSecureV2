using DocSecureV2.Application.DTOs;
using DocSecureV2.Application.Interfaces;
using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace DocSecureV2.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Admin")]
    public class UsersController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IPasswordHasher _hasher;

        public UsersController(AppDbContext context, IPasswordHasher hasher)
        {
            _context = context;
            _hasher = hasher;
        }

        // GET: api/users?page=1&pageSize=10&search=...&deptId=...
        [HttpGet]
        public async Task<IActionResult> GetAll(
            [FromQuery] string? search,
            [FromQuery] int? deptId,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10)
        {
            // 1. Kiểm tra tham số
            if (page < 1) page = 1;
            if (pageSize < 1 || pageSize > 100) pageSize = 10;

            var query = _context.Users
                .Include(u => u.Department)
                .AsQueryable();

            // 2. Tìm kiếm (Tên hoặc Email)
            if (!string.IsNullOrEmpty(search))
            {
                string s = search.ToLower().Trim();
                query = query.Where(u => u.FullName.ToLower().Contains(s) || u.Email.ToLower().Contains(s));
            }

            // 3. Lọc theo Phòng ban
            if (deptId.HasValue && deptId.Value > 0)
            {
                query = query.Where(u => u.DepartmentId == deptId.Value);
            }

            // 4. Đếm tổng số bản ghi
            int totalRecords = await query.CountAsync();

            // 5. Lấy dữ liệu phân trang
            var users = await query
                .OrderByDescending(u => u.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(u => new
                {
                    u.Id,
                    u.FullName,
                    u.Email,
                    u.Role,
                    u.IsActive,
                    DepartmentName = u.Department != null ? u.Department.Name : "Chưa phân loại",
                    DepartmentId = u.DepartmentId,
                    u.CreatedAt
                })
                .ToListAsync();

            // 6. Tính tổng số trang
            int totalPages = (int)Math.Ceiling((double)totalRecords / pageSize);

            // 7. Trả về kết quả
            return Ok(new
            {
                Data = users,
                Meta = new
                {
                    TotalRecords = totalRecords,
                    TotalPages = totalPages,
                    PageCurrent = page,
                    PageSize = pageSize
                }
            });
        }

        // ... CÁC HÀM POST, PUT, DELETE GIỮ NGUYÊN ...

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateUserDto req)
        {
            if (await _context.Users.AnyAsync(u => u.Email == req.Email))
                return BadRequest("Email này đã tồn tại.");

            var newUser = new User
            {
                FullName = req.FullName,
                Email = req.Email,
                PasswordHash = _hasher.Hash(req.Password),
                DepartmentId = req.DepartmentId,
                Role = req.Role,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };

            _context.Users.Add(newUser);
            await _context.SaveChangesAsync();
            return Ok(new { Message = "Tạo nhân viên thành công" });
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateUserDto req)
        {
            if (id != req.Id) return BadRequest("ID không khớp");
            var user = await _context.Users.FindAsync(id);
            if (user == null) return NotFound("User không tồn tại");

            user.FullName = req.FullName;
            user.DepartmentId = req.DepartmentId;
            user.Role = req.Role;

            await _context.SaveChangesAsync();
            return Ok(new { Message = "Cập nhật thành công" });
        }

        [HttpPost("toggle/{id}")]
        public async Task<IActionResult> ToggleStatus(Guid id)
        {
            var user = await _context.Users.FindAsync(id);
            if (user == null) return NotFound();

            var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier)
                             ?? User.FindFirstValue("sub")
                             ?? User.FindFirstValue("http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier");

            if (currentUserId != null && user.Id.ToString().ToLower() == currentUserId.ToLower())
                return BadRequest("Không thể tự khóa chính mình.");

            user.IsActive = !user.IsActive;
            await _context.SaveChangesAsync();
            return Ok(new { Message = user.IsActive ? "Đã mở khóa" : "Đã khóa" });
        }

        [HttpPost("reset-password/{id}")]
        public async Task<IActionResult> ResetPassword(Guid id, [FromBody] AdminResetPasswordDto req)
        {
            var user = await _context.Users.FindAsync(id);
            if (user == null) return NotFound();
            user.PasswordHash = _hasher.Hash(req.NewPassword);
            await _context.SaveChangesAsync();
            return Ok(new { Message = "Đổi mật khẩu thành công" });
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var user = await _context.Users.FindAsync(id);
            if (user == null) return NotFound("User không tồn tại");

            var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier)
                                 ?? User.FindFirstValue("sub")
                                 ?? User.FindFirstValue("http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier");

            if (currentUserId != null && user.Id.ToString().ToLower() == currentUserId.ToLower())
                return BadRequest("Không thể tự xóa chính mình.");

            try
            {
                _context.Users.Remove(user);
                await _context.SaveChangesAsync();
                return Ok(new { Message = "Xóa tài khoản thành công" });
            }
            catch (DbUpdateException ex)
            {
                // Lấy thông tin chi tiết từ inner exception của Postgres
                var inner = ex.InnerException?.Message ?? ex.Message;

                string detailMsg = "Không thể xóa User do còn dữ liệu liên quan.";

                // Nếu muốn hiển thị table hoặc constraint cụ thể
                //if (!string.IsNullOrEmpty(inner))
                //{
                //    if (inner.Contains("FK_"))
                //    {
                //        // Lấy tên FK
                //        var start = inner.IndexOf("constraint \"") + "constraint \"".Length;
                //        var end = inner.IndexOf("\"", start);
                //        var fkName = inner.Substring(start, end - start);
                //        detailMsg += $" Ràng buộc bị vi phạm: {fkName}.";
                //    }
                //    else
                //    {
                //        detailMsg += $" Chi tiết: {inner}";
                //    }
                //}

                return BadRequest(detailMsg);
            }
        }

    }
}