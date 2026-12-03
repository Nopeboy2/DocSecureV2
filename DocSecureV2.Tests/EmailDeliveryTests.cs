using System.Net;
using DocSecureV2.Infrastructure.Mail;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocSecureV2.Tests;

public class EmailDeliveryTests
{
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task ProviderFailureIsReportedToCaller(HttpStatusCode status)
    {
        using var handler = new ResponseHandler(status);
        using var client = new HttpClient(handler);
        var service = new ResendEmailService(client, Config("test-key"), NullLogger<ResendEmailService>.Instance);
        await Assert.ThrowsAsync<EmailDeliveryException>(() => service.SendEmailAsync("user@example.test", "OTP", "Test"));
    }

    [Fact]
    public async Task MissingKeyFailsWithoutSendingRequest()
    {
        using var handler = new ResponseHandler(HttpStatusCode.OK);
        using var client = new HttpClient(handler);
        var service = new ResendEmailService(client, Config(null), NullLogger<ResendEmailService>.Instance);
        await Assert.ThrowsAsync<EmailDeliveryException>(() => service.SendEmailAsync("user@example.test", "OTP", "Test"));
        Assert.False(handler.WasCalled);
    }

    private static IConfiguration Config(string? key) => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["EmailSettings:ResendApiKey"] = key,
        ["EmailSettings:Mail"] = "sender@example.test"
    }).Build();

    private sealed class ResponseHandler(HttpStatusCode status) : HttpMessageHandler
    {
        public bool WasCalled { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            WasCalled = true;
            return Task.FromResult(new HttpResponseMessage(status));
        }
    }
}
