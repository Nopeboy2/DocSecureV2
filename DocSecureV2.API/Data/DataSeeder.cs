using DocSecureV2.Application.Interfaces;
using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace DocSecureV2.API.Data
{
    public class DataSeeder
    {
        private readonly AppDbContext _context;
        private readonly IPasswordHasher _passwordHasher;
        private readonly IConfiguration _configuration;

        public DataSeeder(AppDbContext context, IPasswordHasher passwordHasher, IConfiguration configuration)
        {
            _context = context;
            _passwordHasher = passwordHasher;
            _configuration = configuration;
        }

        public async Task SeedAsync()
        {
            var adminEmail = _configuration["Seed:AdminEmail"]?.Trim();
            if (string.IsNullOrWhiteSpace(adminEmail) ||
                !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(adminEmail))
                throw new InvalidOperationException("Set Seed__AdminEmail to the administrator's email before running --seed.");

            var adminUser = await _context.Users.FirstOrDefaultAsync(u => u.Email == adminEmail);
            var adminPassword = _configuration["Seed:AdminPassword"];
            if (adminUser == null && (string.IsNullOrWhiteSpace(adminPassword) || adminPassword.Length < 12))
                throw new InvalidOperationException("Set Seed__AdminPassword to a password of at least 12 characters before creating an administrator.");
            if (adminUser != null && adminUser.Role != "Admin")
                throw new InvalidOperationException("Seed__AdminEmail belongs to an existing non-administrator account.");

            // 1. TẠO PHÒNG BAN ADMIN
            // Kiểm tra theo Code để chắc chắn
            var adminDept = await _context.Departments.FirstOrDefaultAsync(d => d.Code == "ADMIN");
            if (adminDept == null)
            {
                // Nếu tìm theo tên có rồi thì update code, chưa có thì tạo mới
                adminDept = await _context.Departments.FirstOrDefaultAsync(d => d.Name == "Ban Quan Tri");
                if (adminDept != null)
                {
                    adminDept.Code = "ADMIN"; // Fix lỗi data cũ
                }
                else
                {
                    adminDept = new Department
                    {
                        Name = "Ban Quan Tri",
                        Code = "ADMIN", // <--- BẮT BUỘC CÓ ĐỂ TRÁNH TRÙNG
                        Description = "Phòng ban dành riêng cho Quản trị viên hệ thống"
                    };
                    _context.Departments.Add(adminDept);
                }
                await _context.SaveChangesAsync();
            }

            // 2. TẠO TÀI KHOẢN ADMIN
            if (adminUser == null)
            {
                var hashedPassword = _passwordHasher.Hash(adminPassword!);

                adminUser = new User
                {
                    FullName = _configuration["Seed:AdminFullName"] ?? "Administrator",
                    Email = adminEmail,
                    PasswordHash = hashedPassword,
                    Role = "Admin",
                    DepartmentId = adminDept.Id,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                };
                _context.Users.Add(adminUser);
                await _context.SaveChangesAsync();
            }

            // 3. TẠO CÁC PHÒNG BAN MẪU KHÁC
            // Kiểm tra kỹ từng phòng để tránh add trùng Code
            if (!await _context.Departments.AnyAsync(d => d.Code == "IT"))
            {
                _context.Departments.Add(new Department { Name = "Phòng IT", Code = "IT", Description = "Kỹ thuật" });
            }

            if (!await _context.Departments.AnyAsync(d => d.Code == "HR"))
            {
                _context.Departments.Add(new Department { Name = "Phòng Nhân Sự", Code = "HR", Description = "Nhân sự" });
            }

            await _context.SaveChangesAsync();
        }
    }
}
