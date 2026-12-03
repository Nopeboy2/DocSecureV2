using DocSecureV2.Application.DTOs;
using DocSecureV2.Application.Interfaces;
using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration; // Thêm
using Microsoft.IdentityModel.Tokens; // Thêm
using System.IdentityModel.Tokens.Jwt; // Thêm
using System.Security.Claims; // Thêm
using System.Security.Cryptography; // Thêm
using System.Text; // Thêm
using DocSecureV2.Infrastructure.Mail;
using System.Net;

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
        private readonly IConfiguration _configuration; // Cần thiết để generate token thủ công hoặc dùng JwtProvider

        public AuthController(
            AppDbContext context,
            IPasswordHasher hasher,
            IJwtProvider jwtProvider,
            IEmailService emailService,
            IConfiguration configuration)
        {
            _context = context;
            _hasher = hasher;
            _jwtProvider = jwtProvider;
            _emailService = emailService;
            _configuration = configuration;
        }

        // --- BƯỚC 1: ĐĂNG NHẬP (CHECK PASS -> GỬI PIN) ---
        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginRequestDto request)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == request.Email);

            // 1. Kiểm tra User & Pass
            if (user == null || !_hasher.Verify(request.Password, user.PasswordHash))
            {
                return Unauthorized("Sai tài khoản hoặc mật khẩu.");
            }

            // 2. Kiểm tra trạng thái
            if (!user.IsActive) return StatusCode(403, "Tài khoản đang bị khóa.");

            // --- LOGIC 2FA ---

            // 3. Tạo mã PIN ngẫu nhiên 6 số
            var pinCode = RandomNumberGenerator.GetInt32(100000, 999999).ToString();

            // 4. Tạo SessionId tạm thời (để client gửi lại ở bước 2)
            var tempSessionId = Guid.NewGuid().ToString();

            // 5. Lưu vào DB
            user.TwoFactorCode = pinCode;
            user.TwoFactorExpiry = DateTime.UtcNow.AddMinutes(3); // Hết hạn sau 3 phút
            user.TempSessionId = tempSessionId;

            await _context.SaveChangesAsync();

            // Wait for delivery before confirming that the OTP was sent.
            try
            {
                    string subject = "[DocSecure] Mã xác thực đăng nhập";
                    string body = $@"
                        <div style='font-family: Arial, sans-serif; padding: 20px; border: 1px solid #e0e0e0; border-radius: 5px;'>
                            <h3 style='color: #0d6efd;'>Xin chào {WebUtility.HtmlEncode(user.FullName)},</h3>
                            <p>Bạn vừa yêu cầu đăng nhập vào hệ thống DocSecure.</p>
                            <p>Mã xác thực (OTP) của bạn là:</p>
                            <h2 style='color: #d9534f; letter-spacing: 5px; background: #f8f9fa; padding: 10px; display: inline-block; border-radius: 5px;'>{pinCode}</h2>
                            <p style='color: #6c757d; font-size: 0.9em;'>Mã này sẽ hết hạn sau 3 phút. Tuyệt đối không chia sẻ mã này cho ai khác.</p>
                        </div>
                    ";
                    await _emailService.SendEmailAsync(user.Email, subject, body);
            }
            catch (EmailDeliveryException)
            {
                user.TwoFactorCode = null;
                user.TwoFactorExpiry = null;
                user.TempSessionId = null;
                await _context.SaveChangesAsync();
                return StatusCode(503, "Không gửi được mã xác thực. Vui lòng thử lại sau.");
            }

            // 7. Trả về TempToken thay vì JWT thật
            // Client sẽ dùng TempToken này để gọi API verify-2fa
            return Ok(new
            {
                Require2FA = true,
                TempToken = tempSessionId,
                Message = $"Mã xác thực đã được gửi tới {HideEmail(user.Email)}"
            });
        }

        // --- BƯỚC 2: XÁC THỰC MÃ PIN (CHECK PIN -> TRẢ TOKEN) ---
        [HttpPost("verify-2fa")]
        public async Task<IActionResult> VerifyTwoFactor([FromBody] Login2FADto request)
        {
            // Tìm user dựa trên TempToken
            var user = await _context.Users.FirstOrDefaultAsync(u => u.TempSessionId == request.TempToken);

            if (user == null) return Unauthorized("Phiên đăng nhập không hợp lệ hoặc đã hết hạn.");

            if (!user.IsActive || string.IsNullOrWhiteSpace(request.TempToken) ||
                string.IsNullOrWhiteSpace(user.TwoFactorCode) || !user.TwoFactorExpiry.HasValue)
                return Unauthorized("Phiên đăng nhập không hợp lệ.");

            // Kiểm tra mã PIN
            if (user.TwoFactorCode != request.Code)
            {
                return BadRequest("Mã xác thực không đúng.");
            }

            // Kiểm tra thời hạn
            if (user.TwoFactorExpiry < DateTime.UtcNow)
            {
                return BadRequest("Mã xác thực đã hết hạn. Vui lòng gửi lại mã mới.");
            }

            // --- NẾU ĐÚNG HẾT -> CẤP TOKEN THẬT ---

            // Xóa mã PIN cũ để không dùng lại được (Bảo mật)
            user.TwoFactorCode = null;
            user.TwoFactorExpiry = null;
            user.TempSessionId = null;
            await _context.SaveChangesAsync();

            // Tạo JWT Token thật để đăng nhập
            // (Bạn có thể dùng _jwtProvider nếu class đó public, hoặc dùng hàm private bên dưới)
            var token = _jwtProvider.GenerateToken(user);

            return Ok(new { Token = token });
        }

        // --- GỬI LẠI MÃ (RESEND) ---
        [HttpPost("resend-2fa")]
        public async Task<IActionResult> ResendTwoFactor([FromBody] Resend2FADto request)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.TempSessionId == request.TempToken);
            if (user == null) return Unauthorized("Phiên làm việc không tồn tại.");
            if (!user.IsActive || string.IsNullOrWhiteSpace(request.TempToken))
                return Unauthorized("Phiên làm việc không hợp lệ.");

            // Tạo mã mới
            var newPin = RandomNumberGenerator.GetInt32(100000, 999999).ToString();

            var previousCode = user.TwoFactorCode;
            var previousExpiry = user.TwoFactorExpiry;
            user.TwoFactorCode = newPin;
            user.TwoFactorExpiry = DateTime.UtcNow.AddMinutes(3); // Reset thời gian 3 phút
            await _context.SaveChangesAsync();

            // Gửi mail lại
            try
            {
                    await _emailService.SendEmailAsync(user.Email, "[DocSecure] Mã xác thực mới",
                        $"<h3>Mã mới của bạn là: <b style='color:red'>{newPin}</b></h3>");
            }
            catch (EmailDeliveryException)
            {
                user.TwoFactorCode = previousCode;
                user.TwoFactorExpiry = previousExpiry;
                await _context.SaveChangesAsync();
                return StatusCode(503, "Không gửi được mã xác thực. Vui lòng thử lại sau.");
            }

            return Ok(new { Message = "Đã gửi lại mã xác thực." });
        }

        // --- Helper: Ẩn Email ---
        private string HideEmail(string email)
        {
            if (string.IsNullOrEmpty(email) || !email.Contains("@")) return email;
            var parts = email.Split('@');
            var name = parts[0];
            if (name.Length > 2) name = name.Substring(0, 2) + "***";
            return name + "@" + parts[1];
        }

        // --- CÁC HÀM KHÁC (REGISTER, FORGOT PASSWORD) GIỮ NGUYÊN ---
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
                IsActive = false,
                CreatedAt = DateTime.UtcNow
            };
            _context.Users.Add(user);
            await _context.SaveChangesAsync();
            return Ok(new { Message = "Đăng ký thành công. Vui lòng chờ duyệt." });
        }

        [HttpPost("forgot-password")]
        public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordDto request)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == request.Email);
            if (user == null) return BadRequest("Không tìm thấy email.");
            if (!user.IsActive) return BadRequest("Tài khoản đang bị khóa.");

            var token = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
            user.PasswordResetToken = token;
            user.PasswordResetTokenExpires = DateTime.UtcNow.AddMinutes(15);
            await _context.SaveChangesAsync();

            var baseUrl = _configuration["App:BaseUrl"];
            if (string.IsNullOrWhiteSpace(baseUrl))
                return StatusCode(503, "Chưa cấu hình địa chỉ website.");
            var resetLink = $"{baseUrl.TrimEnd('/')}/ResetPassword?token={Uri.EscapeDataString(token)}&email={Uri.EscapeDataString(user.Email)}";

            try
            {
                await _emailService.SendEmailAsync(user.Email, "Quên mật khẩu - DocSecure",
                    $@"<h3>Yêu cầu đặt lại mật khẩu</h3><p><a href='{WebUtility.HtmlEncode(resetLink)}'>Bấm vào đây</a></p>");
            }
            catch (EmailDeliveryException)
            {
                return StatusCode(503, "Không gửi được email. Vui lòng thử lại sau.");
            }

            return Ok("Đã gửi email hướng dẫn.");
        }

        [HttpPost("reset-password")]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordDto request)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == request.Email);
            if (user == null) return BadRequest("User không tồn tại.");

            if (string.IsNullOrWhiteSpace(request.Token) || string.IsNullOrWhiteSpace(user.PasswordResetToken) ||
                !user.PasswordResetTokenExpires.HasValue || user.PasswordResetToken != request.Token ||
                user.PasswordResetTokenExpires < DateTime.UtcNow)
                return BadRequest("Link xác nhận không đúng hoặc đã hết hạn.");

            user.PasswordHash = _hasher.Hash(request.NewPassword);
            user.PasswordResetToken = null;
            user.PasswordResetTokenExpires = null;
            await _context.SaveChangesAsync();

            return Ok("Đổi mật khẩu thành công.");
        }
    }
}
