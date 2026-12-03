using System.Text;
using DocSecureV2.API.Data;
using DocSecureV2.API.Services;
using DocSecureV2.Application.Interfaces;
using DocSecureV2.Infrastructure;
using DocSecureV2.Infrastructure.Authentication;
using DocSecureV2.Infrastructure.Interceptors;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using DocSecureV2.Infrastructure.FileStorage;
using DocSecureV2.Infrastructure.Mail;
using Microsoft.AspNetCore.Identity.UI.Services;
using System.Security.Claims;
using DocSecureV2.API.Configuration;

var migrateDatabase = args.Contains("--migrate");
var seedDatabase = args.Contains("--seed");
var builder = WebApplication.CreateBuilder(args.Where(arg => arg is not "--migrate" and not "--seed").ToArray());
var connectionString = DeploymentConfiguration.DatabaseConnection(builder.Configuration, builder.Environment.IsDevelopment());

// Run these commands once before deployment, outside HTTP instance startup.
if (migrateDatabase || seedDatabase)
{
    await using var database = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
        .UseNpgsql(connectionString).Options);
    if (migrateDatabase)
    {
        await database.Database.MigrateAsync();
        Console.WriteLine("Database migrations completed.");
    }
    if (seedDatabase)
    {
        await new DataSeeder(database, new PasswordHasher(), builder.Configuration).SeedAsync();
        Console.WriteLine("Database seed completed.");
    }
    return;
}

DeploymentConfiguration.ValidateWeb(builder.Configuration, builder.Environment.IsDevelopment());

// Hosting platforms supply PORT for container traffic; local profiles use their own URLs.
var portText = builder.Configuration["PORT"];
if (!string.IsNullOrWhiteSpace(portText))
{
    if (!int.TryParse(portText, out var port) || port is < 1 or > 65535)
        throw new InvalidOperationException("PORT must be between 1 and 65535.");
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

var jwtSettings = JwtSettings.Load(builder.Configuration);
builder.Services.AddSingleton(jwtSettings);
var key = Encoding.UTF8.GetBytes(jwtSettings.Key);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidAudience = jwtSettings.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(key),

            RoleClaimType = ClaimTypes.Role,
            NameClaimType = ClaimTypes.Name,

            ClockSkew = TimeSpan.Zero
        };

    });
builder.Services.AddScoped<DocSecureV2.Infrastructure.AI.IAiService, DocSecureV2.Infrastructure.AI.GeminiService>();
builder.Services.AddRazorPages();
builder.Services.AddHttpClient<ResendEmailService>(client => client.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddTransient<IEmailSender>(sp => sp.GetRequiredService<ResendEmailService>());
builder.Services.AddTransient<IEmailService>(sp => sp.GetRequiredService<ResendEmailService>());
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddScoped<IFileStorageService, MinioStorageService>();

builder.Services.AddSwaggerGen(c =>
{
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        { new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }, new string[] {} }
    });
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IPasswordHasher, PasswordHasher>();
builder.Services.AddScoped<IJwtProvider, JwtProvider>();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddScoped<RlsInterceptor>();
builder.Services.AddScoped<DataSeeder>();

builder.Services.AddDbContext<AppDbContext>((sp, options) =>
{
    var interceptor = sp.GetRequiredService<RlsInterceptor>();
    options.UseNpgsql(connectionString).AddInterceptors(interceptor);
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseStaticFiles();
// Production HTTPS terminates at the hosting proxy. Public links use App:BaseUrl.
if (app.Environment.IsDevelopment())
    app.UseHttpsRedirection();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapRazorPages();

app.Run();
