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

        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] RegisterDto request)
        {
            // 1. Check Email trùng
            if (await _context.Users.AnyAsync(u => u.Email == request.Email))
                return BadRequest("Email đã tồn tại");

            // 2. Tạo User & Hash Password
            var user = new User
            {
                Id = Guid.NewGuid(),
                Email = request.Email,
                FullName = request.FullName,
                DepartmentId = request.DepartmentId,
                PasswordHash = _hasher.Hash(request.Password), // <--- Băm mật khẩu
                Role = "Staff" // Mặc định là nhân viên
            };

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            return Ok(new { Message = "Đăng ký thành công" });
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginDto request)
        {
            // 1. Tìm user
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == request.Email);
            if (user == null) return Unauthorized("Sai tài khoản hoặc mật khẩu");

            // 2. Verify Password
            if (!_hasher.Verify(request.Password, user.PasswordHash))
                return Unauthorized("Sai tài khoản hoặc mật khẩu");

            // 3. Cấp Token
            var token = _jwtProvider.GenerateToken(user);

            return Ok(new { Token = token });
        }
        [HttpPost("forgot-password")]
        public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordDto request)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == request.Email);
            if (user == null) return BadRequest("Không tìm thấy email.");

            // 1. Tạo Token ngẫu nhiên (dùng GUID hoặc Random Hex)
            var token = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));

            // 2. Lưu vào DB (Hết hạn sau 15 phút)
            user.PasswordResetToken = token;
            user.PasswordResetTokenExpires = DateTime.UtcNow.AddMinutes(15);
            await _context.SaveChangesAsync();

            // 3. Gửi Mail
            var resetLink = $"Mã reset của bạn là: {token}"; // Ở thực tế sẽ là Link Click
            await _emailService.SendEmailAsync(user.Email, "Quên mật khẩu",
                $"<h1>Yêu cầu cấp lại mật khẩu</h1><p>Mã xác nhận của bạn là: <b>{token}</b></p>");

            return Ok("Đã gửi email hướng dẫn.");
        }

        [HttpPost("reset-password")]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordDto request)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == request.Email);
            if (user == null) return BadRequest("User không tồn tại.");

            // 1. Kiểm tra Token
            if (user.PasswordResetToken != request.Token || user.PasswordResetTokenExpires < DateTime.UtcNow)
            {
                return BadRequest("Mã xác nhận không đúng hoặc đã hết hạn.");
            }

            // 2. Đổi mật khẩu mới
            user.PasswordHash = _hasher.Hash(request.NewPassword);

            // 3. Xóa Token đã dùng
            user.PasswordResetToken = null;
            user.PasswordResetTokenExpires = null;

            await _context.SaveChangesAsync();

            return Ok("Đổi mật khẩu thành công.");
        }
    }
}