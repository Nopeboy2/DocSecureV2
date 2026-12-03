using System.Net.Http.Headers;
using System.Net.Mail;
using System.Net.Http.Json;
using DocSecureV2.Application.Interfaces;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DocSecureV2.Infrastructure.Mail;

public sealed class EmailDeliveryException : Exception
{
    public EmailDeliveryException(string message, Exception? innerException = null) : base(message, innerException) { }
}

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
        var fromEmail = _configuration["EmailSettings:Mail"];
        var displayName = _configuration["EmailSettings:DisplayName"] ?? "DocSecure";
        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(fromEmail))
            throw new EmailDeliveryException("EmailSettings__ResendApiKey and EmailSettings__Mail are required.");

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails")
            {
                Content = JsonContent.Create(new
                {
                    from = new MailAddress(fromEmail, displayName).ToString(),
                    to = new[] { email },
                    subject,
                    html = htmlMessage
                })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            using var response = await _httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("Resend rejected email delivery with HTTP {StatusCode}.", (int)response.StatusCode);
                throw new EmailDeliveryException("Email provider rejected delivery.");
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or FormatException)
        {
            _logger.LogError("Email delivery failed ({FailureType}).", ex.GetType().Name);
            throw new EmailDeliveryException("Unable to deliver email.", ex);
        }
    }
}
