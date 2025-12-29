using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System;
using System.Net;
using System.Net.Mail;
using System.Threading.Tasks;
using DocSecureV2.Application.Interfaces;

namespace DocSecureV2.Infrastructure.Mail
{
    public class SmtpEmailService : IEmailSender, IEmailService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<SmtpEmailService> _logger;

        public SmtpEmailService(IConfiguration configuration, ILogger<SmtpEmailService> logger)
        {
            _configuration = configuration;
            _logger = logger;
        }

        public async Task SendEmailAsync(string email, string subject, string htmlMessage)
        {
            // 1. Lấy cấu hình
            var host = _configuration["EmailSettings:Host"];
            var portString = _configuration["EmailSettings:Port"];
            var fromEmail = _configuration["EmailSettings:Mail"];
            var password = _configuration["EmailSettings:Password"];
            var displayName = _configuration["EmailSettings:DisplayName"] ?? "DocSecure System";
            var enableSslString = _configuration["EmailSettings:EnableSsl"]; // Thêm cấu hình này

            // 2. Validate cấu hình quan trọng
            if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(fromEmail))
            {
                _logger.LogError("❌ [SMTP] Thiếu cấu hình Host hoặc Email gửi đi. Kiểm tra appsettings.json.");
                return;
            }

            // 3. Xử lý Port & SSL
            if (!int.TryParse(portString, out int port)) port = 587; // Mặc định 587

            bool enableSsl;
            if (!bool.TryParse(enableSslString, out enableSsl))
            {
                // Nếu không cấu hình, tự động đoán dựa trên port
                enableSsl = (port != 25 && port != 1025);
            }

            // --- LOG DEBUG (Chỉ hiện warning để dễ thấy trong console development) ---
            _logger.LogWarning("📨 [SMTP] Đang gửi mail...");
            _logger.LogWarning($"   - To: {email}");
            _logger.LogWarning($"   - Subject: {subject}");
            _logger.LogWarning($"   - Host: {host}:{port} | SSL: {enableSsl}");
            // Lưu ý: Không log nội dung HTML ở production để bảo mật mã OTP
            // ---------------------------------------------------------------------

            try
            {
                using (var message = new MailMessage())
                {
                    message.From = new MailAddress(fromEmail, displayName);
                    message.To.Add(new MailAddress(email));
                    message.Subject = subject;
                    message.Body = htmlMessage;
                    message.IsBodyHtml = true;

                    using (var client = new SmtpClient(host, port))
                    {
                        client.UseDefaultCredentials = false;
                        client.Credentials = new NetworkCredential(fromEmail, password ?? "");
                        client.EnableSsl = enableSsl;
                        client.DeliveryMethod = SmtpDeliveryMethod.Network;
                        client.Timeout = 10000; // 10 giây timeout

                        await client.SendMailAsync(message);
                        _logger.LogInformation($"✅ [SMTP] Gửi thành công tới: {email}");
                    }
                }
            }
            catch (SmtpException smtpEx)
            {
                _logger.LogError(smtpEx, $"❌ [SMTP ERROR] Lỗi kết nối SMTP: {smtpEx.StatusCode} - {smtpEx.Message}");
                // Có thể throw lại để Controller biết là gửi lỗi
                // throw; 
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"❌ [GENERAL ERROR] Lỗi không xác định khi gửi mail tới {email}");
            }
        }
    }
}