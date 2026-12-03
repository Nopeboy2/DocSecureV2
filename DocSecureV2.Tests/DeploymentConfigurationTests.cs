using DocSecureV2.API.Configuration;
using DocSecureV2.Infrastructure.FileStorage;
using Microsoft.Extensions.Configuration;

namespace DocSecureV2.Tests;

public class DeploymentConfigurationTests
{
    [Theory]
    [InlineData("Host=localhost;Database=docs;Username=app;SSL Mode=VerifyFull")]
    [InlineData("Host=db.example.test;Database=docs;Username=app;SSL Mode=Disable")]
    [InlineData("")]
    public void InvalidProductionDatabaseIsRejected(string connection)
    {
        var config = Config(new() { ["ConnectionStrings:DefaultConnection"] = connection });
        Assert.Throws<InvalidOperationException>(() => DeploymentConfiguration.DatabaseConnection(config, false));
    }

    [Fact]
    public void ValidCloudConfigurationIsAccepted()
    {
        var config = Config(new());
        DeploymentConfiguration.DatabaseConnection(config, false);
        DeploymentConfiguration.ValidateWeb(config, false);
        Assert.True(MinioSettings.Load(config).UseSSL);
    }

    [Theory]
    [InlineData("MinioSettings:UseSSL", "false")]
    [InlineData("MinioSettings:Endpoint", "localhost:9000")]
    [InlineData("MinioSettings:Endpoint", "https://storage.example.test")]
    [InlineData("EmailSettings:ResendApiKey", "")]
    [InlineData("EmailSettings:Mail", "")]
    [InlineData("App:BaseUrl", "http://docs.example.test")]
    public void IncompleteProductionWebConfigurationIsRejected(string name, string value)
    {
        Assert.Throws<InvalidOperationException>(() => DeploymentConfiguration.ValidateWeb(Config(new() { [name] = value }), false));
    }

    private static IConfiguration Config(Dictionary<string, string?> overrides)
    {
        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = "Host=db.example.test;Database=docs;Username=app;SSL Mode=VerifyFull",
            ["MinioSettings:Endpoint"] = "storage.example.test",
            ["MinioSettings:AccessKey"] = "test-access-key",
            ["MinioSettings:SecretKey"] = "test-secret-key",
            ["MinioSettings:BucketName"] = "documents",
            ["EmailSettings:ResendApiKey"] = "test-key",
            ["EmailSettings:Mail"] = "sender@example.test",
            ["App:BaseUrl"] = "https://docs.example.test"
        };
        foreach (var entry in overrides) settings[entry.Key] = entry.Value;
        return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    }
}
