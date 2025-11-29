using DocSecureV2.Application.Interfaces;
using MailKit.Net.Smtp;
using MimeKit;

namespace DocSecureV2.Infrastructure.Mail
{
    public class SmtpEmailService : IEmailService
    {
        // Cấu hình cứng cho Mailpit (Docker)
        private const string SmtpHost = "localhost";
        private const int SmtpPort = 1025; // Cổng SMTP của Mailpit
        private const string SenderName = "DocSecure System";
        private const string SenderEmail = "no-reply@docsecure.com";

        public async Task SendEmailAsync(string toEmail, string subject, string body)
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(SenderName, SenderEmail));
            message.To.Add(new MailboxAddress("", toEmail));
            message.Subject = subject;

            var bodyBuilder = new BodyBuilder { HtmlBody = body };
            message.Body = bodyBuilder.ToMessageBody();

            using var client = new SmtpClient();
            // Kết nối tới Mailpit (không cần SSL/TLS cho môi trường dev)
            await client.ConnectAsync(SmtpHost, SmtpPort, false);
            await client.SendAsync(message);
            await client.DisconnectAsync(true);
        }
    }
}