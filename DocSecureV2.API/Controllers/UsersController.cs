using DocSecureV2.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DocSecureV2.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Admin")] // <--- CHỈ ADMIN MỚI ĐƯỢC GỌI
    public class UsersController : ControllerBase
    {
        private readonly AppDbContext _context;

        public UsersController(AppDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            // Lấy danh sách user kèm tên phòng ban
            var users = await _context.Users
                .Include(u => u.Department)
                .Select(u => new
                {
                    u.Id,
                    u.FullName,
                    u.Email,
                    u.Role,
                    Department = u.Department.Name
                })
                .ToListAsync();

            return Ok(users);
        }

        // Bạn có thể thêm API Xóa User tại đây nếu muốn
    }
}