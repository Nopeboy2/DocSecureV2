using DocSecureV2.Infrastructure.FileStorage;
using Npgsql;

namespace DocSecureV2.API.Configuration;

public static class DeploymentConfiguration
{
    public static string DatabaseConnection(IConfiguration configuration, bool isDevelopment)
    {
        var connection = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException("ConnectionStrings__DefaultConnection is required.");
        NpgsqlConnectionStringBuilder parsed;
        try { parsed = new NpgsqlConnectionStringBuilder(connection); }
        catch (ArgumentException) { throw new InvalidOperationException("ConnectionStrings__DefaultConnection must be a PostgreSQL connection string."); }
        if (string.IsNullOrWhiteSpace(parsed.Host) || string.IsNullOrWhiteSpace(parsed.Database) || string.IsNullOrWhiteSpace(parsed.Username))
            throw new InvalidOperationException("The PostgreSQL connection must specify Host, Database and Username.");
        if (!isDevelopment && (IsLocalHost(parsed.Host) || parsed.SslMode is SslMode.Disable or SslMode.Allow or SslMode.Prefer))
            throw new InvalidOperationException("Production PostgreSQL must use an external host and SSL Mode=VerifyFull (or another required TLS mode).");
        return connection;
    }

    public static void ValidateWeb(IConfiguration configuration, bool isDevelopment)
    {
        var storage = MinioSettings.Load(configuration);
        if (!isDevelopment && (!storage.UseSSL || IsLocalHost(new Uri($"https://{storage.Endpoint}").Host)))
            throw new InvalidOperationException("Production MinIO/S3 must use a public endpoint with MinioSettings__UseSSL=true.");

        if (string.IsNullOrWhiteSpace(configuration["EmailSettings:ResendApiKey"]) ||
            string.IsNullOrWhiteSpace(configuration["EmailSettings:Mail"]) ||
            !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(configuration["EmailSettings:Mail"]))
            throw new InvalidOperationException("Set EmailSettings__ResendApiKey and EmailSettings__Mail to a verified Resend sender.");

        if (!Uri.TryCreate(configuration["App:BaseUrl"], UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != "https" && (baseUri.Scheme != "http" || !isDevelopment)) ||
            baseUri.AbsolutePath != "/" || !string.IsNullOrEmpty(baseUri.Query) ||
            !string.IsNullOrEmpty(baseUri.Fragment) || !string.IsNullOrEmpty(baseUri.UserInfo))
            throw new InvalidOperationException("App__BaseUrl must be the public website origin, using HTTPS in production.");
    }

    private static bool IsLocalHost(string host) => host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
        host.Equals("postgres", StringComparison.OrdinalIgnoreCase) || host.Equals("minio", StringComparison.OrdinalIgnoreCase) ||
        (System.Net.IPAddress.TryParse(host, out var address) && System.Net.IPAddress.IsLoopback(address));
}
