using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure.Authentication;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace DocSecureV2.Tests;

public class JwtSettingsTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("too-short")]
    public void MissingOrShortKeyIsRejected(string? key)
    {
        var configuration = Configuration(key);
        Assert.Throws<InvalidOperationException>(() => JwtSettings.Load(configuration));
    }

    [Fact]
    public void GeneratedTokenUsesValidatedSettingsAndPreservesAdminRole()
    {
        var settings = JwtSettings.Load(Configuration(new string('x', 64)));
        var user = new User { Id = Guid.NewGuid(), Email = "admin@example.test", FullName = "Administrator", Role = "Admin", DepartmentId = 1 };
        var token = new JwtProvider(settings).GenerateToken(user);
        var principal = new JwtSecurityTokenHandler().ValidateToken(token, new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = settings.Issuer,
            ValidateAudience = true,
            ValidAudience = settings.Audience,
            ValidateLifetime = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.Key)),
            RoleClaimType = ClaimTypes.Role,
            NameClaimType = ClaimTypes.Name
        }, out _);

        Assert.True(principal.IsInRole("Admin"));
        Assert.Equal(user.FullName, principal.Identity!.Name);
        Assert.Equal(user.Id.ToString(), principal.FindFirstValue(ClaimTypes.NameIdentifier));
    }

    private static IConfiguration Configuration(string? key) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["JwtSettings:Key"] = key,
            ["JwtSettings:Issuer"] = "DocSecureV2",
            ["JwtSettings:Audience"] = "DocSecureV2User",
            ["JwtSettings:DurationInMinutes"] = "60"
        }).Build();
}
