using System.Security.Claims;
using DocSecureV2.Application.Interfaces;

namespace DocSecureV2.API.Services
{
    public class CurrentUserService : ICurrentUserService
    {
        private readonly IHttpContextAccessor _httpContextAccessor;

        public CurrentUserService(IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        public string? UserId
        {
            get
            {
                var user = _httpContextAccessor.HttpContext?.User;
                if (user == null) return null;

                // CÁCH SỬA LỖI: Thử tìm theo cả 2 tên

                // 1. Thử tìm theo tên chuẩn .NET (NameIdentifier) - Đây là cái nó đang tự đổi thành
                var id = user.FindFirstValue(ClaimTypes.NameIdentifier);

                // 2. Nếu không thấy, thử tìm theo tên gốc JWT ("sub")
                if (string.IsNullOrEmpty(id))
                {
                    id = user.FindFirstValue("sub");
                }

                return id;
            }
        }

        public string? DepartmentId
        {
            get
            {
                // Tìm claim "departmentId" (Lưu ý: claim custom thường không bị đổi tên, nhưng cứ check kỹ)
                return _httpContextAccessor.HttpContext?.User?.FindFirstValue("departmentId");
            }
        }

        public string? Role
        {
            get
            {
                // Thử tìm theo chuẩn .NET trước
                var role = _httpContextAccessor.HttpContext?.User?.FindFirstValue(ClaimTypes.Role);

                // Nếu không thấy thì tìm theo "role"
                if (string.IsNullOrEmpty(role))
                {
                    role = _httpContextAccessor.HttpContext?.User?.FindFirstValue("role");
                }
                return role;
            }
        }
    }
}