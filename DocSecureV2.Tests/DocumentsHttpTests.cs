using System.Net;
using System.Net.Http.Headers;
using System.Text;
using DocSecureV2.API.Controllers;
using DocSecureV2.API.Services;
using DocSecureV2.Application.DTOs;
using DocSecureV2.Application.Interfaces;
using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using DocSecureV2.Infrastructure.AI;
using DocSecureV2.Infrastructure.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Moq;

namespace DocSecureV2.Tests;

public class DocumentsHttpTests : IAsyncLifetime
{
    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _documentId = Guid.NewGuid();
    private readonly JwtSettings _jwt = new(new string('t', 64), "http-test", "http-test-client", 5);
    private readonly Mock<IFileStorageService> _storage = new();

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddControllers().AddApplicationPart(typeof(DocumentsController).Assembly);
        var databaseName = Guid.NewGuid().ToString();
        builder.Services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(databaseName));
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
        _storage.Setup(s => s.UploadFileAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync("stored-file");
        builder.Services.AddSingleton(_storage.Object);
        builder.Services.AddSingleton(Mock.Of<IAiService>());
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
            o.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = _jwt.Issuer,
                ValidAudience = _jwt.Audience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.Key))
            });
        builder.Services.AddAuthorization();
        _app = builder.Build();
        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.MapControllers();
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Users.Add(new User { Id = _userId, Email = "user@example.test", FullName = "Test User", DepartmentId = 1 });
            db.Documents.Add(new Document { Id = _documentId, Title = "Test", MinioObjectName = "file", ContentType = "text/plain", CreatedBy = _userId });
            await db.SaveChangesAsync();
        }
        await _app.StartAsync();
        var address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        _client = new HttpClient { BaseAddress = new Uri(address) };
    }

    [Theory]
    [InlineData(null, HttpStatusCode.Unauthorized)]
    [InlineData("Staff", HttpStatusCode.Forbidden)]
    [InlineData("Admin", HttpStatusCode.OK)]
    public async Task DeleteEnforcesAdminAuthorizationThroughHttp(string? role, HttpStatusCode expected)
    {
        Authenticate(role);
        using var response = await _client.DeleteAsync($"/api/Documents/{_documentId}");
        Assert.Equal(expected, response.StatusCode);
        using var scope = _app.Services.CreateScope();
        var doc = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Documents.FindAsync(_documentId);
        Assert.NotNull(doc);
        Assert.Equal(expected == HttpStatusCode.OK, doc.IsDeleted);
    }

    [Theory]
    [InlineData(DocumentUploadLimits.MaxFileBytes, HttpStatusCode.OK)]
    [InlineData(DocumentUploadLimits.MaxFileBytes + 1, HttpStatusCode.RequestEntityTooLarge)]
    [InlineData(DocumentUploadLimits.MaxRequestBytes + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task UploadEnforcesFourMegabyteLimit(int size, HttpStatusCode expected)
    {
        Authenticate("Staff");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("Uploaded document"), "Title");
        form.Add(new StringContent("Draft"), "Status");
        var file = new ByteArrayContent(new byte[size]);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "File", "document.bin");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/Documents") { Content = form };
        using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        Assert.Equal(expected, response.StatusCode);
        _storage.Verify(s => s.UploadFileAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>()),
            expected == HttpStatusCode.OK ? Times.Once() : Times.Never());
    }

    private void Authenticate(string? role)
    {
        if (role == null) return;
        var token = new JwtProvider(_jwt).GenerateToken(new User
        {
            Id = _userId, Email = "user@example.test", FullName = "Test User", Role = role, DepartmentId = 1
        });
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    public async Task DisposeAsync()
    {
        _client?.Dispose();
        if (_app != null) await _app.DisposeAsync();
    }
}
