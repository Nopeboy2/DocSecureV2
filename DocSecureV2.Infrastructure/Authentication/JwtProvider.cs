using DocSecureV2.Application.Interfaces;
using DocSecureV2.Domain.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace DocSecureV2.Infrastructure.Authentication
{
    public class JwtProvider : IJwtProvider
    {
        private readonly IConfiguration _configuration;

        public JwtProvider(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public string GenerateToken(User user)
        {
            // 1. Lấy Key từ cấu hình (Phải khớp 100% với Program.cs)
            // Lưu ý: Dùng "Key" thay vì "SecretKey" để khớp với appsettings.json
            var secretKey = _configuration["JwtSettings:Key"] ?? "SecretKey_Must_Be_Very_Long_For_Security_Reasons";
            var key = Encoding.UTF8.GetBytes(secretKey);

            var issuer = _configuration["JwtSettings:Issuer"];
            var audience = _configuration["JwtSettings:Audience"];
            var durationInMinutes = int.Parse(_configuration["JwtSettings:DurationInMinutes"] ?? "60");

            // 2. Tạo Claims (Thông tin chứa trong Token)
            var claims = new List<Claim>
            {
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
                
                // QUAN TRỌNG: Đặt tên claim đúng chuẩn để Frontend và Backend nhận diện
                new Claim("unique_name", user.FullName), // Name
                new Claim("role", user.Role),            // Role
                
                new Claim("DepartmentId", user.DepartmentId.ToString())
            };

            // 3. Ký Token
            var signingCredentials = new SigningCredentials(
                new SymmetricSecurityKey(key),
                SecurityAlgorithms.HmacSha256
            );

            var token = new JwtSecurityToken(
                issuer,
                audience,
                claims,
                null, // NotBefore
                DateTime.UtcNow.AddMinutes(durationInMinutes), // Expires
                signingCredentials
            );

            return new JwtSecurityTokenHandler().WriteToken(token);
        }
    }
}