using System.Text;
using Microsoft.Extensions.Configuration;

namespace DocSecureV2.Infrastructure.Authentication;

public sealed record JwtSettings(string Key, string Issuer, string Audience, int DurationInMinutes)
{
    public static JwtSettings Load(IConfiguration configuration)
    {
        var key = configuration["JwtSettings:Key"];
        if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32)
            throw new InvalidOperationException("Set JwtSettings__Key to a secret containing at least 32 UTF-8 bytes.");

        var issuer = configuration["JwtSettings:Issuer"];
        var audience = configuration["JwtSettings:Audience"];
        if (string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(audience))
            throw new InvalidOperationException("JwtSettings__Issuer and JwtSettings__Audience are required.");

        var durationText = configuration["JwtSettings:DurationInMinutes"] ?? "60";
        if (!int.TryParse(durationText, out var duration) || duration < 1 || duration > 1440)
            throw new InvalidOperationException("JwtSettings__DurationInMinutes must be between 1 and 1440.");

        return new JwtSettings(key, issuer, audience, duration);
    }
}
