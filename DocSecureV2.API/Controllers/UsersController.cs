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
    [Authorize(Roles = "Admin")] // BẢO MẬT: Chỉ Admin mới được truy cập Controller này
    public class UsersController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IPasswordHasher _hasher;

        public UsersController(AppDbContext context, IPasswordHasher hasher)
        {
            _context = context;
            _hasher = hasher;
        }

        // GET: api/users (Lấy danh sách nhân viên)
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var users = await _context.Users
                .Include(u => u.Department) // Join để lấy tên phòng ban
                .OrderByDescending(u => u.CreatedAt)
                .Select(u => new
                {
                    u.Id,
                    u.FullName,
                    u.Email,
                    u.Role,
                    u.IsActive, // Trạng thái: True (Hoạt động) / False (Bị khóa)
                    DepartmentName = u.Department != null ? u.Department.Name : "Chưa phân loại",
                    DepartmentId = u.DepartmentId,
                    u.CreatedAt
                })
                .ToListAsync();

            return Ok(users);
        }

        // POST: api/users (Admin tạo nhân viên mới)
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateUserDto req)
        {
            // 1. Kiểm tra Email trùng
            if (await _context.Users.AnyAsync(u => u.Email == req.Email))
                return BadRequest("Email này đã tồn tại trong hệ thống.");

            // 2. Tạo User mới
            var newUser = new User
            {
                // Id = Guid.NewGuid(), // Tự sinh nếu DB không hỗ trợ
                FullName = req.FullName,
                Email = req.Email,

                // Mã hóa mật khẩu trước khi lưu
                PasswordHash = _hasher.Hash(req.Password),

                DepartmentId = req.DepartmentId,
                Role = req.Role,

                // Admin tạo thì mặc định cho phép hoạt động luôn
                IsActive = true,

                CreatedAt = DateTime.UtcNow
            };

            _context.Users.Add(newUser);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Tạo nhân viên thành công" });
        }

        // PUT: api/users/{id} (Cập nhật thông tin cơ bản)
        [HttpPut("{id}")]
        public async Task<IActionResult> Update(Guid id, [FromBody] UpdateUserDto req)
        {
            if (id != req.Id) return BadRequest("ID không khớp");

            var user = await _context.Users.FindAsync(id);
            if (user == null) return NotFound("User không tồn tại");

            // Cập nhật thông tin
            user.FullName = req.FullName;
            user.DepartmentId = req.DepartmentId;

            // Cho phép Admin thăng chức/giáng chức nhân viên
            user.Role = req.Role;

            await _context.SaveChangesAsync();
            return Ok(new { Message = "Cập nhật thành công" });
        }

        // POST: api/users/toggle/{id} (Khóa / Mở khóa tài khoản)
        [HttpPost("toggle/{id}")]
        public async Task<IActionResult> ToggleStatus(Guid id)
        {
            var user = await _context.Users.FindAsync(id);
            if (user == null) return NotFound("User không tồn tại");

            // BẢO MẬT: Chặn Admin tự khóa tài khoản của chính mình
            // Lấy ID người đang đăng nhập từ Token
            var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier)
                             ?? User.FindFirstValue("sub")
                             ?? User.FindFirstValue("http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier");

            if (currentUserId != null && user.Id.ToString().ToLower() == currentUserId.ToLower())
            {
                return BadRequest("Bạn không thể tự khóa tài khoản của chính mình.");
            }

            // Đảo ngược trạng thái (Active -> Inactive và ngược lại)
            user.IsActive = !user.IsActive;
            await _context.SaveChangesAsync();

            var statusMsg = user.IsActive ? "Đã mở khóa (Kích hoạt)" : "Đã khóa tài khoản";
            return Ok(new { Message = statusMsg });
        }

        // POST: api/users/reset-password/{id} (Admin cấp lại mật khẩu mới)
        [HttpPost("reset-password/{id}")]
        // SỬA LỖI: Dùng đúng tên AdminResetPasswordDto
        public async Task<IActionResult> ResetPassword(Guid id, [FromBody] AdminResetPasswordDto req)
        {
            var user = await _context.Users.FindAsync(id);
            if (user == null) return NotFound("User không tồn tại");

            // Mã hóa mật khẩu mới trước khi lưu
            user.PasswordHash = _hasher.Hash(req.NewPassword);

            await _context.SaveChangesAsync();

            return Ok(new { Message = "Đã đặt lại mật khẩu thành công" });
        }
    }
}