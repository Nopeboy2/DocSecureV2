using DocSecureV2.API.Controllers;
using DocSecureV2.Application.DTOs;
using DocSecureV2.Application.Interfaces;
using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;
using System.Reflection;

namespace DocSecureV2.Tests
{
    public class UsersControllerTests
    {
        // Helper lấy property từ Anonymous Object
        private T GetProperty<T>(object obj, string propertyName)
        {
            if (obj == null) return default(T);
            var property = obj.GetType().GetProperty(propertyName);
            if (property == null) return default(T);
            return (T)property.GetValue(obj);
        }

        private AppDbContext GetDatabaseContext()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;
            var context = new AppDbContext(options);
            context.Database.EnsureCreated();
            return context;
        }

        // ==========================================
        // 1. TEST GET ALL (Đã sửa logic lấy Meta)
        // ==========================================
        [Fact]
        public async Task GetAll_Returns_Correct_Filtered_Data()
        {
            // Arrange
            var db = GetDatabaseContext();
            db.Users.Add(new User { Id = Guid.NewGuid(), FullName = "Nguyen Van A", Email = "a@test.com", DepartmentId = 1, IsActive = true, CreatedAt = DateTime.Now });
            db.Users.Add(new User { Id = Guid.NewGuid(), FullName = "Tran Thi B", Email = "b@test.com", DepartmentId = 2, IsActive = true, CreatedAt = DateTime.Now });
            await db.SaveChangesAsync();

            var controller = new UsersController(db, new Mock<IPasswordHasher>().Object);

            // Act: Tìm kiếm chữ "Nguyen"
            var result = await controller.GetAll("Nguyen", null, 1, 10) as OkObjectResult;

            // Assert
            Assert.NotNull(result);

            // --- SỬA LỖI TẠI ĐÂY ---
            // Vì UsersController trả về cấu trúc { Data, Meta: { TotalRecords } }
            // Nên ta phải lấy object "Meta" ra trước.
            var metaObj = GetProperty<object>(result.Value, "Meta");
            var totalRecords = GetProperty<int>(metaObj, "TotalRecords");

            Assert.Equal(1, totalRecords);
        }

        // ==========================================
        // 2. TEST CREATE
        // ==========================================
        [Fact]
        public async Task Create_Returns_Ok_And_Hashes_Password()
        {
            var db = GetDatabaseContext();
            var mockHasher = new Mock<IPasswordHasher>();
            mockHasher.Setup(x => x.Hash(It.IsAny<string>())).Returns("hashed_secret");

            var controller = new UsersController(db, mockHasher.Object);
            var newUser = new CreateUserDto { FullName = "New User", Email = "new@test.com", Password = "123", DepartmentId = 1 };

            var result = await controller.Create(newUser) as OkObjectResult;

            Assert.Equal(200, result.StatusCode);
            var userInDb = await db.Users.FirstOrDefaultAsync(u => u.Email == "new@test.com");
            Assert.NotNull(userInDb);
            Assert.Equal("hashed_secret", userInDb.PasswordHash);
        }

        [Fact]
        public async Task Create_Returns_BadRequest_If_Email_Exists()
        {
            var db = GetDatabaseContext();
            db.Users.Add(new User { Email = "duplicate@test.com" });
            await db.SaveChangesAsync();

            var controller = new UsersController(db, new Mock<IPasswordHasher>().Object);
            var result = await controller.Create(new CreateUserDto { Email = "duplicate@test.com" }) as BadRequestObjectResult;

            Assert.Equal(400, result.StatusCode);
        }

        // ==========================================
        // 3. TEST TOGGLE STATUS
        // ==========================================
        [Fact]
        public async Task ToggleStatus_Locks_Target_User()
        {
            // Arrange
            var db = GetDatabaseContext();
            var targetId = Guid.NewGuid();
            db.Users.Add(new User { Id = targetId, IsActive = true });
            await db.SaveChangesAsync();

            var controller = new UsersController(db, new Mock<IPasswordHasher>().Object);

            // Giả lập HttpContext để tránh lỗi Null Reference
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) }
            };

            // Act
            var result = await controller.ToggleStatus(targetId) as OkObjectResult;

            // Assert
            var user = await db.Users.FindAsync(targetId);
            Assert.False(user.IsActive);

            var msg = GetProperty<string>(result.Value, "Message");
            Assert.Equal("Đã khóa", msg); // Hoặc "Đã mở khóa" tùy trạng thái ban đầu
        }

        [Fact]
        public async Task ToggleStatus_Prevents_Self_Locking()
        {
            // Arrange
            var db = GetDatabaseContext();
            var myId = Guid.NewGuid();
            db.Users.Add(new User { Id = myId, IsActive = true });
            await db.SaveChangesAsync();

            var controller = new UsersController(db, new Mock<IPasswordHasher>().Object);

            // Giả lập User đang đăng nhập là myId
            var claims = new[] { new Claim(ClaimTypes.NameIdentifier, myId.ToString()) };
            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = principal }
            };

            // Act
            var result = await controller.ToggleStatus(myId) as BadRequestObjectResult;

            // Assert
            Assert.Equal(400, result.StatusCode);
            Assert.Equal("Không thể tự khóa chính mình.", result.Value);
        }

        // ==========================================
        // 4. TEST RESET PASSWORD
        // ==========================================
        [Fact]
        public async Task ResetPassword_Updates_Hash()
        {
            var db = GetDatabaseContext();
            var userId = Guid.NewGuid();
            db.Users.Add(new User { Id = userId, PasswordHash = "old_hash" });
            await db.SaveChangesAsync();

            var mockHasher = new Mock<IPasswordHasher>();
            mockHasher.Setup(x => x.Hash("new_pass")).Returns("new_hash");

            var controller = new UsersController(db, mockHasher.Object);

            var result = await controller.ResetPassword(userId, new AdminResetPasswordDto { NewPassword = "new_pass" }) as OkObjectResult;

            Assert.Equal(200, result.StatusCode);
            var user = await db.Users.FindAsync(userId);
            Assert.Equal("new_hash", user.PasswordHash);
        }
    }
}