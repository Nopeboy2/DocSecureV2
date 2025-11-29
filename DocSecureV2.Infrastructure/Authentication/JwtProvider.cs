using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using DocSecureV2.Application.Interfaces;
using DocSecureV2.Domain.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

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
            var section = _configuration.GetSection("JwtSettings");
            var key = Encoding.UTF8.GetBytes(section["SecretKey"]!);

            // 1. Tạo các Claim (Thông tin nhét vào thẻ bài)
            // QUAN TRỌNG: Đây là nơi ta truyền UserId và DeptId để RLS dùng sau này
            var claims = new List<Claim>
            {
                new(JwtRegisteredClaimNames.Sub, user.Id.ToString()), // User ID chuẩn
                new(JwtRegisteredClaimNames.Email, user.Email),
                new("departmentId", user.DepartmentId?.ToString() ?? ""), // Custom Claim
                new("role", user.Role) // Custom Claim
            };

            // 2. Ký tên (Signing)
            var signingCredentials = new SigningCredentials(
                new SymmetricSecurityKey(key),
                SecurityAlgorithms.HmacSha256);

            // 3. Tạo Token
            var tokenDescriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(claims),
                Expires = DateTime.UtcNow.AddMinutes(double.Parse(section["ExpiryMinutes"]!)),
                Issuer = section["Issuer"],
                Audience = section["Audience"],
                SigningCredentials = signingCredentials
            };

            var tokenHandler = new JwtSecurityTokenHandler();
            var token = tokenHandler.CreateToken(tokenDescriptor);

            return tokenHandler.WriteToken(token);
        }
    }
}