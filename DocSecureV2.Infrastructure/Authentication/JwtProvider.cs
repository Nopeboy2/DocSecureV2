using DocSecureV2.Application.Interfaces;
using DocSecureV2.Domain.Entities;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace DocSecureV2.Infrastructure.Authentication
{
    public class JwtProvider : IJwtProvider
    {
        private readonly JwtSettings _settings;

        public JwtProvider(JwtSettings settings)
        {
            _settings = settings;
        }

        public string GenerateToken(User user)
        {
            var key = Encoding.UTF8.GetBytes(_settings.Key);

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
                _settings.Issuer,
                _settings.Audience,
                claims,
                null, // NotBefore
                DateTime.UtcNow.AddMinutes(_settings.DurationInMinutes), // Expires
                signingCredentials
            );

            return new JwtSecurityTokenHandler().WriteToken(token);
        }
    }
}
