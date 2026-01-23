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
using System.IdentityModel.Tokens.Jwt;
using DocSecureV2.Infrastructure.FileStorage;
using DocSecureV2.Infrastructure.Mail;
using Microsoft.AspNetCore.Identity.UI.Services;
using System.Security.Claims;

// 1. XÓA DÒNG .Clear() ĐỂ DÙNG CHUẨN MẶC ĐỊNH CỦA MICROSOFT
// JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear(); <--- Đã comment lại

var builder = WebApplication.CreateBuilder(args);

var jwtSettings = builder.Configuration.GetSection("JwtSettings");
var key = Encoding.UTF8.GetBytes(jwtSettings["Key"] ?? "SecretKey_Must_Be_Very_Long_For_Security_Reasons");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSettings["Issuer"],
            ValidAudience = jwtSettings["Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(key),

            // --- SỬA LỖI TẠI ĐÂY: DÙNG ĐÚNG TÊN CLAIM TRONG LOG ---
            // Token của bạn đang dùng chuẩn URL dài, nên ta phải khai báo đúng y hệt
            RoleClaimType = "http://schemas.microsoft.com/ws/2008/06/identity/claims/role",
            NameClaimType = "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name",
            // -----------------------------------------------------

            ClockSkew = TimeSpan.Zero
        };

        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = context =>
            {
                // Log kiểm tra lần cuối
                Console.ForegroundColor = ConsoleColor.Cyan;
                var user = context.Principal.Identity.Name;
                var isAdmin = context.Principal.IsInRole("Admin");
                Console.WriteLine($"\n>>> [AUTH] User: {user} | IsAdmin: {isAdmin}");

                if (!isAdmin)
                {
                    Console.ForegroundColor = ConsoleColor.Yellow;
                    Console.WriteLine(">>> CẢNH BÁO: Vẫn chưa nhận diện được Admin. Kiểm tra lại tên Role trong Database.");
                }
                Console.ResetColor();
                return Task.CompletedTask;
            }
        };
    });
builder.Services.AddScoped<DocSecureV2.Infrastructure.AI.IAiService, DocSecureV2.Infrastructure.AI.GeminiService>();
builder.Services.AddRazorPages();
builder.Services.AddTransient<IEmailSender, SmtpEmailService>();
builder.Services.AddTransient<IEmailService, SmtpEmailService>();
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

// Register Redis distributed cache
builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = builder.Configuration.GetValue<string>("Redis:Configuration");
    options.InstanceName = builder.Configuration.GetValue<string>("Redis:InstanceName");
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
builder.Services.AddDbContext<AppDbContext>((sp, options) =>
{
    var interceptor = sp.GetRequiredService<RlsInterceptor>();
    options.UseNpgsql(connectionString).AddInterceptors(interceptor);
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    try
    {
        var seeder = scope.ServiceProvider.GetRequiredService<DataSeeder>();
        await seeder.SeedAsync();
    }
    catch (Exception ex)
    {
        Console.WriteLine("Lỗi Seeding: " + ex.Message);
    }
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseStaticFiles();
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapRazorPages();

app.Run();