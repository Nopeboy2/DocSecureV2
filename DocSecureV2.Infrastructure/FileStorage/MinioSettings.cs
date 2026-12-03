using Microsoft.Extensions.Configuration;

namespace DocSecureV2.Infrastructure.FileStorage;

public sealed record MinioSettings(string Endpoint, string AccessKey, string SecretKey, string BucketName, bool UseSSL, string? Region)
{
    public static MinioSettings Load(IConfiguration configuration)
    {
        string Required(string name) => !string.IsNullOrWhiteSpace(configuration[$"MinioSettings:{name}"])
            ? configuration[$"MinioSettings:{name}"]!
            : throw new InvalidOperationException($"MinioSettings__{name} is required.");

        var endpoint = Required("Endpoint").Trim();
        if (endpoint.Contains("://") || !Uri.TryCreate($"https://{endpoint}", UriKind.Absolute, out var uri) ||
            string.IsNullOrWhiteSpace(uri.Host) || uri.AbsolutePath != "/" || !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) || !string.IsNullOrEmpty(uri.UserInfo))
            throw new InvalidOperationException("MinioSettings__Endpoint must contain a hostname and optional port, without a URL scheme or path.");

        return new MinioSettings(endpoint, Required("AccessKey"), Required("SecretKey"),
            Required("BucketName"), configuration.GetValue("MinioSettings:UseSSL", true),
            configuration["MinioSettings:Region"]);
    }
}
