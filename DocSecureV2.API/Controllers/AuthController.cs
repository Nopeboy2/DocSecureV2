using DocSecureV2.Application.DTOs;
using DocSecureV2.Application.Interfaces;
using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DocSecureV2.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IPasswordHasher _hasher;
        private readonly IJwtProvider _jwtProvider;
        private readonly IEmailService _emailService;

        public AuthController(AppDbContext context, IPasswordHasher hasher, IJwtProvider jwtProvider, IEmailService emailService)
        {
            _context = context;
            _hasher = hasher;
            _jwtProvider = jwtProvider;
            _emailService = emailService;
        }

        // ... (Giữ nguyên các hàm Register, Login cũ) ...
        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] RegisterRequestDto request)
        {
            if (await _context.Users.AnyAsync(u => u.Email == request.Email)) return BadRequest("Email đã tồn tại");
            var dept = await _context.Departments.FirstOrDefaultAsync(d => d.Name == request.Department);
            var deptId = dept?.Id ?? 1;

            var user = new User
            {
                Email = request.Email,
                FullName = request.FullName,
                DepartmentId = deptId,
                PasswordHash = _hasher.Hash(request.Password),
                Role = "Staff",
                IsActive = false, // Chờ duyệt
                CreatedAt = DateTime.UtcNow
            };
            _context.Users.Add(user);
            await _context.SaveChangesAsync();
            return Ok(new { Message = "Đăng ký thành công. Vui lòng chờ duyệt." });
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginRequestDto request)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == request.Email);
            if (user == null) return Unauthorized("Sai tài khoản hoặc mật khẩu");
            if (!user.IsActive) return StatusCode(403, "Tài khoản đang bị khóa.");
            if (!_hasher.Verify(request.Password, user.PasswordHash)) return Unauthorized("Sai tài khoản hoặc mật khẩu");

            var token = _jwtProvider.GenerateToken(user);
            return Ok(new { Token = token });
        }
        // ------------------------------------------------

        // --- SỬA HÀM NÀY: TẠO LINK THAY VÌ MÃ ---
        [HttpPost("forgot-password")]
        public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordDto request)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == request.Email);
            if (user == null) return BadRequest("Không tìm thấy email.");
            if (!user.IsActive) return BadRequest("Tài khoản đang bị khóa.");

            // Tạo Token
            var token = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));

            // Lưu vào DB
            user.PasswordResetToken = token;
            user.PasswordResetTokenExpires = DateTime.UtcNow.AddMinutes(15);
            await _context.SaveChangesAsync();

            // --- TẠO LINK RESET ---
            // Lấy địa chỉ trang web hiện tại (ví dụ: https://localhost:7083)
            var baseUrl = $"{Request.Scheme}://{Request.Host}";
            // Tạo link đầy đủ
            var resetLink = $"{baseUrl}/ResetPassword?token={token}&email={user.Email}";

            // Gửi Mail chứa Link
            await _emailService.SendEmailAsync(user.Email, "Quên mật khẩu - DocSecure",
                $@"
                <h3>Yêu cầu đặt lại mật khẩu</h3>
                <p>Vui lòng bấm vào đường dẫn bên dưới để đặt lại mật khẩu của bạn:</p>
                <p><a href='{resetLink}'>Bấm vào đây để đặt lại mật khẩu</a></p>
                <p>Hoặc copy link này vào trình duyệt:</p>
                <p>{resetLink}</p>
                <p><i>Link này sẽ hết hạn sau 15 phút.</i></p>
                ");

            return Ok("Đã gửi email hướng dẫn.");
        }

        [HttpPost("reset-password")]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordDto request)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == request.Email);
            if (user == null) return BadRequest("User không tồn tại.");

            if (user.PasswordResetToken != request.Token || user.PasswordResetTokenExpires < DateTime.UtcNow)
            {
                return BadRequest("Link xác nhận không đúng hoặc đã hết hạn. Vui lòng yêu cầu lại.");
            }

            user.PasswordHash = _hasher.Hash(request.NewPassword);
            user.PasswordResetToken = null;
            user.PasswordResetTokenExpires = null;

            await _context.SaveChangesAsync();

            return Ok("Đổi mật khẩu thành công.");
        }
    }
}