using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Net.Mail;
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
            // --- TÍNH NĂNG MỚI: In nội dung mail ra Console (Dự phòng cho Dev) ---
            _logger.LogWarning("================ EMAIL DEBUG ================");
            _logger.LogWarning($"To: {email}");
            _logger.LogWarning($"Subject: {subject}");
            _logger.LogWarning($"Content: {htmlMessage}");
            _logger.LogWarning("=============================================");
            // ---------------------------------------------------------------------

            var host = _configuration["EmailSettings:Host"];
            var portString = _configuration["EmailSettings:Port"];
            var fromEmail = _configuration["EmailSettings:Mail"];
            var password = _configuration["EmailSettings:Password"];
            var displayName = _configuration["EmailSettings:DisplayName"];

            if (!int.TryParse(portString, out int port))
            {
                port = 587;
                _logger.LogWarning($"[SMTP] Có lỗi parse port '{portString}'. Dùng mặc định {port}.");
            }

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
                        // Cấu hình chuẩn cho Mailpit (Docker) và Gmail
                        client.DeliveryMethod = SmtpDeliveryMethod.Network;
                        client.Timeout = 5000; // 5 giây timeout để không treo app

                        if (port == 1025 || port == 25)
                        {
                            client.EnableSsl = false; // Mailpit không dùng SSL
                        }
                        else
                        {
                            client.EnableSsl = true; // Gmail/Outlook cần SSL
                        }

                        client.UseDefaultCredentials = false;
                        client.Credentials = new NetworkCredential(fromEmail, password ?? "");

                        await client.SendMailAsync(message);
                        _logger.LogInformation($"✅ [SMTP] Đã gửi mail thành công tới: {email}");
                    }
                }
            }
            catch (Exception ex)
            {
                // Chỉ log lỗi chứ KHÔNG throw exception để tránh làm crash app người dùng
                // Vì ta đã in nội dung ra console rồi, họ vẫn có thể thao tác tiếp được.
                _logger.LogError(ex, $"❌ [SMTP] Gửi mail thất bại tới {email}. Hãy kiểm tra Console để lấy link.");
            }
        }
    }
}