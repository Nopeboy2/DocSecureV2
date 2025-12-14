using DocSecureV2.Application.Interfaces;
using Microsoft.AspNetCore.Identity.UI.Services; // <--- 1. BẮT BUỘC CÓ DÒNG NÀY
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Net.Mail;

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
            var host = _configuration["EmailSettings:Host"];
            var port = int.Parse(_configuration["EmailSettings:Port"]);
            var fromEmail = _configuration["EmailSettings:Mail"];
            var password = _configuration["EmailSettings:Password"];
            var displayName = _configuration["EmailSettings:DisplayName"];

            try
            {
                var message = new MailMessage
                {
                    From = new MailAddress(fromEmail, displayName),
                    Subject = subject,
                    Body = htmlMessage,
                    IsBodyHtml = true
                };
                message.To.Add(new MailAddress(email));

                using (var client = new SmtpClient(host, port))
                {
                    client.EnableSsl = true;
                    client.UseDefaultCredentials = false;
                    client.Credentials = new NetworkCredential(fromEmail, password);
                    await client.SendMailAsync(message);
                    _logger.LogInformation($"✅ [SMTP] Sent to: {email}");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError($"❌ [SMTP] Error: {ex.Message}");
                throw;
            }
        }
    }
}