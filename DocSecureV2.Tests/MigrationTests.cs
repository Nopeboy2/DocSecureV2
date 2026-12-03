using DocSecureV2.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DocSecureV2.Tests;

public class MigrationTests
{
    [Fact]
    public void FullMigrationChainCanGeneratePostgresDeploymentScriptWithoutConnecting()
    {
        using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=offline;Username=test").Options);
        var migrations = context.Database.GetMigrations().ToArray();
        Assert.Equal("20251129043803_InitialCreate", migrations.First());
        Assert.Equal("20261203000000_ConfigureDocumentPolicies", migrations.Last());
        var script = context.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
        Assert.Contains("CREATE TABLE", script);
        Assert.Contains(migrations.Last(), script);
    }
}
