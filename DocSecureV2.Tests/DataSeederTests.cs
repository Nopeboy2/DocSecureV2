using DocSecureV2.API.Data;
using DocSecureV2.Application.Interfaces;
using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;

namespace DocSecureV2.Tests;

public class DataSeederTests
{
    [Fact]
    public async Task MissingAdminCredentialsDoNotCreateDefaultAccounts()
    {
        await using var db = CreateDatabase();
        var seeder = new DataSeeder(db, Mock.Of<IPasswordHasher>(), new ConfigurationBuilder().Build());
        await Assert.ThrowsAsync<InvalidOperationException>(() => seeder.SeedAsync());
        Assert.Empty(db.Users);
        Assert.Empty(db.Departments);
    }

    [Fact]
    public async Task SeedCreatesConfiguredAdminOnceAndDoesNotResetPassword()
    {
        await using var db = CreateDatabase();
        var hasher = new Mock<IPasswordHasher>();
        hasher.Setup(h => h.Hash("a-long-test-password")).Returns("hashed-password");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Seed:AdminEmail"] = "owner@example.test",
            ["Seed:AdminPassword"] = "a-long-test-password"
        }).Build();
        var seeder = new DataSeeder(db, hasher.Object, config);

        await seeder.SeedAsync();
        var admin = await db.Users.SingleAsync();
        admin.PasswordHash = "changed-password";
        await db.SaveChangesAsync();
        await seeder.SeedAsync();

        Assert.Single(db.Users);
        Assert.Equal("owner@example.test", admin.Email);
        Assert.Equal("Admin", admin.Role);
        Assert.True(admin.IsActive);
        Assert.Equal("changed-password", admin.PasswordHash);
        hasher.Verify(h => h.Hash(It.IsAny<string>()), Times.Once);
    }

    private static AppDbContext CreateDatabase() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
}
