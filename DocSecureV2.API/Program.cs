using System.Text;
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
JwtSecurityTokenHandler.DefaultInboundClaimTypeMap.Clear();
var builder = WebApplication.CreateBuilder(args);

// 1. Cấu hình JWT Authentication
var jwtSettings = builder.Configuration.GetSection("JwtSettings");
var key = Encoding.UTF8.GetBytes(jwtSettings["SecretKey"]!);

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
            IssuerSigningKey = new SymmetricSecurityKey(key)
        };
    });
builder.Services.AddRazorPages();
builder.Services.AddTransient<IEmailSender, SmtpEmailService>();
builder.Services.AddTransient<IEmailService, SmtpEmailService>();
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddScoped<IFileStorageService, MinioStorageService>();
// 2. Cấu hình Swagger có nút "Authorize" (Ổ khóa)
builder.Services.AddSwaggerGen(c =>
{
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "Nhập chuỗi Token vào đây. Ví dụ: Bearer eyJhbGciOi...",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            new string[] {}
        }
    });
});

// 3. Đăng ký các Service cốt lõi
builder.Services.AddHttpContextAccessor(); // Cần cái này để đọc Token
builder.Services.AddScoped<IPasswordHasher, PasswordHasher>();
builder.Services.AddScoped<IJwtProvider, JwtProvider>();

// --- QUAN TRỌNG: THAY MOCK BẰNG REAL SERVICE ---
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
// -----------------------------------------------

builder.Services.AddScoped<RlsInterceptor>();

builder.Services.AddDbContext<AppDbContext>((sp, options) =>
{
    var interceptor = sp.GetRequiredService<RlsInterceptor>();
    // Dùng user thường (app_user) để RLS hoạt động
    options.UseNpgsql("Host=localhost;Port=5433;Database=doc_db;Username=app_user;Password=AppPass123!")
           .AddInterceptors(interceptor);
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseStaticFiles();
app.UseHttpsRedirection();

// 4. Kích hoạt Middleware theo đúng thứ tự này
app.UseAuthentication(); // <--- Xác thực danh tính (Ai?)
app.UseAuthorization();  // <--- Xác thực quyền hạn (Được làm gì?)

app.MapControllers();
app.MapRazorPages();
// Tự động chuyển hướng từ trang chủ "/" sang "/Login"
app.MapGet("/", async context =>
{
    context.Response.Redirect("/Login");
    await Task.CompletedTask;
});
app.Run();