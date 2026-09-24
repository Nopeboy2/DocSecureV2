using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using DocSecureV2.Application.Interfaces;

namespace DocSecureV2.Infrastructure.Mail
{
    // Gửi mail qua Resend HTTP API (port 443) thay vì SMTP thô, vì nhiều PaaS
    // (Railway Free/Hobby, Render free...) chặn outbound port 25/465/587.
    public class ResendEmailService : IEmailSender, IEmailService
    {
        private readonly HttpClient _httpClient;
        private readonly IConfiguration _configuration;
        private readonly ILogger<ResendEmailService> _logger;

        public ResendEmailService(HttpClient httpClient, IConfiguration configuration, ILogger<ResendEmailService> logger)
        {
            _httpClient = httpClient;
            _configuration = configuration;
            _logger = logger;
        }

        public async Task SendEmailAsync(string email, string subject, string htmlMessage)
        {
            var apiKey = _configuration["EmailSettings:ResendApiKey"];
            var fromEmail = _configuration["EmailSettings:Mail"] ?? "onboarding@resend.dev";
            var displayName = _configuration["EmailSettings:DisplayName"] ?? "DocSecure System";

            if (string.IsNullOrEmpty(apiKey))
            {
                _logger.LogError("❌ [Resend] Thiếu cấu hình EmailSettings:ResendApiKey.");
                return;
            }

            _logger.LogWarning("📨 [Resend] Đang gửi mail tới: {Email} | Subject: {Subject}", email, subject);

            try
            {
                var payload = new
                {
                    from = $"{displayName} <{fromEmail}>",
                    to = new[] { email },
                    subject,
                    html = htmlMessage
                };

                using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails")
                {
                    Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
                };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

                var response = await _httpClient.SendAsync(request);
                var body = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    _logger.LogInformation("✅ [Resend] Gửi thành công tới: {Email}", email);
                }
                else
                {
                    _logger.LogError("❌ [Resend ERROR] {Status}: {Body}", response.StatusCode, body);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ [Resend ERROR] Lỗi không xác định khi gửi mail tới {Email}", email);
            }
        }
    }
}
