using DocSecureV2.Application.Interfaces;
using System.Security.Claims;

namespace DocSecureV2.API.Services
{
    public class CurrentUserService : ICurrentUserService
    {
        private readonly IHttpContextAccessor _httpContextAccessor;

        public CurrentUserService(IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        // Lấy ID người dùng (Hỗ trợ cả chuẩn nameidentifier và sub)
        public string? UserId
        {
            get
            {
                var user = _httpContextAccessor.HttpContext?.User;
                if (user == null) return null;

                return user.FindFirstValue(ClaimTypes.NameIdentifier) // Chuẩn .NET
                    ?? user.FindFirstValue("sub")                     // Chuẩn JWT gốc
                    ?? user.FindFirstValue("http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier");
            }
        }

        // Lấy ID phòng ban (Từ claim "DepartmentId")
        public string? DepartmentId
        {
            get
            {
                return _httpContextAccessor.HttpContext?.User?.FindFirst("DepartmentId")?.Value;
            }
        }

        // --- BỔ SUNG: Lấy Role để sửa lỗi Interface ---
        public string? Role
        {
            get
            {
                // Tìm claim "role" (do JwtProvider và Program.cs đã cấu hình tên này)
                return _httpContextAccessor.HttpContext?.User?.FindFirst("role")?.Value
                    ?? _httpContextAccessor.HttpContext?.User?.FindFirst(ClaimTypes.Role)?.Value;
            }
        }
    }
}