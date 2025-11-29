using DocSecureV2.Application.Interfaces;

namespace DocSecureV2.API.Services
{
    // Class giả lập User đang đăng nhập (Manager phòng IT)
    public class MockCurrentUserService : ICurrentUserService
    {
        // ID giả định của User (Sau này sẽ lấy từ Token thật)
        public string? UserId => "11111111-1111-1111-1111-111111111111";

        // ID phòng ban: 1 (Phòng IT)
        public string? DepartmentId => "1";

        // Role: Manager
        public string? Role => "Manager";
    }
}