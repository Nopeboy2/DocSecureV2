using DocSecureV2.API.Controllers;
using DocSecureV2.Application.DTOs;
using DocSecureV2.Application.Interfaces;
using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;
using System;
using System.Threading.Tasks;
using Xunit;
using DocSecureV2.Infrastructure.Mail;

namespace DocSecureV2.Tests
{
    public class AuthControllerTests
    {
        // Mock các dependencies
        private readonly Mock<IPasswordHasher> _mockHasher;
        private readonly Mock<IJwtProvider> _mockJwtProvider;
        private readonly Mock<IEmailService> _mockEmailService;
        private readonly Mock<IConfiguration> _mockConfig;

        public AuthControllerTests()
        {
            _mockHasher = new Mock<IPasswordHasher>();
            _mockJwtProvider = new Mock<IJwtProvider>();
            _mockEmailService = new Mock<IEmailService>();
            _mockConfig = new Mock<IConfiguration>();
            _mockConfig.Setup(c => c["App:BaseUrl"]).Returns("https://docs.example.test");
        }

        // Helper tạo DB ảo riêng biệt cho từng test case
        private DbContextOptions<AppDbContext> GetDbOptions(string dbName)
        {
            return new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName: dbName)
                .Options;
        }

        // ==========================================
        // TEST LOGIN (BƯỚC 1)
        // ==========================================

        [Fact]
        public async Task Login_ValidCredentials_ReturnsOk_And_Sends2FA()
        {
            // 1. Arrange
            var dbName = Guid.NewGuid().ToString();
            using var context = new AppDbContext(GetDbOptions(dbName));

            // Tạo user mẫu
            var user = new User
            {
                Id = Guid.NewGuid(),
                Email = "test@example.com",
                PasswordHash = "hashed_pass",
                IsActive = true,
                FullName = "Tester"
            };
            context.Users.Add(user);
            await context.SaveChangesAsync();

            // Mock check pass đúng
            _mockHasher.Setup(h => h.Verify("password123", "hashed_pass")).Returns(true);

            var controller = new AuthController(context, _mockHasher.Object, _mockJwtProvider.Object, _mockEmailService.Object, _mockConfig.Object);

            // 2. Act
            var result = await controller.Login(new LoginRequestDto { Email = "test@example.com", Password = "password123" });

            // 3. Assert
            var okResult = Assert.IsType<OkObjectResult>(result);
            dynamic value = okResult.Value;

            // Kiểm tra kết quả trả về
            Assert.True((bool)value.GetType().GetProperty("Require2FA").GetValue(value, null));
            string tempToken = (string)value.GetType().GetProperty("TempToken").GetValue(value, null);
            Assert.False(string.IsNullOrEmpty(tempToken));

            // Kiểm tra DB đã lưu mã PIN và TempSessionId chưa
            var userInDb = await context.Users.FirstAsync();
            Assert.NotNull(userInDb.TwoFactorCode);
            Assert.Equal(tempToken, userInDb.TempSessionId);

            // Delivery must complete before the response is returned.
            _mockEmailService.Verify(x => x.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }

        [Fact]
        public async Task Login_WrongPassword_ReturnsUnauthorized()
        {
            // 1. Arrange
            var dbName = Guid.NewGuid().ToString();
            using var context = new AppDbContext(GetDbOptions(dbName));
            context.Users.Add(new User { Email = "test@example.com", PasswordHash = "hashed_pass", IsActive = true });
            await context.SaveChangesAsync();

            _mockHasher.Setup(h => h.Verify("wrong", "hashed_pass")).Returns(false);

            var controller = new AuthController(context, _mockHasher.Object, _mockJwtProvider.Object, _mockEmailService.Object, _mockConfig.Object);

            // 2. Act
            var result = await controller.Login(new LoginRequestDto { Email = "test@example.com", Password = "wrong" });

            // 3. Assert
            var unauthorized = Assert.IsType<UnauthorizedObjectResult>(result);
            Assert.Equal("Sai tài khoản hoặc mật khẩu.", unauthorized.Value);
        }

        [Fact]
        public async Task Login_LockedAccount_ReturnsForbidden()
        {
            // 1. Arrange
            var dbName = Guid.NewGuid().ToString();
            using var context = new AppDbContext(GetDbOptions(dbName));
            // User bị khóa (IsActive = false)
            context.Users.Add(new User { Email = "test@example.com", PasswordHash = "hashed_pass", IsActive = false });
            await context.SaveChangesAsync();

            _mockHasher.Setup(h => h.Verify(It.IsAny<string>(), It.IsAny<string>())).Returns(true);

            var controller = new AuthController(context, _mockHasher.Object, _mockJwtProvider.Object, _mockEmailService.Object, _mockConfig.Object);

            // 2. Act
            var result = await controller.Login(new LoginRequestDto { Email = "test@example.com", Password = "any" });

            // 3. Assert
            var objectResult = Assert.IsType<ObjectResult>(result);
            Assert.Equal(403, objectResult.StatusCode);
            Assert.Equal("Tài khoản đang bị khóa.", objectResult.Value);
        }

        // ==========================================
        // TEST VERIFY 2FA (BƯỚC 2)
        // ==========================================

        [Fact]
        public async Task Login_WaitsForDeliveryBeforeReturningSuccess()
        {
            await using var context = new AppDbContext(GetDbOptions(Guid.NewGuid().ToString()));
            context.Users.Add(new User { Email = "wait@example.test", PasswordHash = "hash", IsActive = true });
            await context.SaveChangesAsync();
            _mockHasher.Setup(h => h.Verify("password", "hash")).Returns(true);
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var delivered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _mockEmailService.Setup(e => e.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .Returns(async () => { started.TrySetResult(true); await delivered.Task; });
            var controller = new AuthController(context, _mockHasher.Object, _mockJwtProvider.Object, _mockEmailService.Object, _mockConfig.Object);
            var login = controller.Login(new LoginRequestDto { Email = "wait@example.test", Password = "password" });
            try
            {
                await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Assert.False(login.IsCompleted);
            }
            finally { delivered.TrySetResult(true); }
            Assert.IsType<OkObjectResult>(await login);
        }

        [Fact]
        public async Task Login_EmailFailureReturnsUnavailableAndClearsOtpSession()
        {
            await using var context = new AppDbContext(GetDbOptions(Guid.NewGuid().ToString()));
            var user = new User { Email = "fail@example.test", PasswordHash = "hash", IsActive = true };
            context.Users.Add(user);
            await context.SaveChangesAsync();
            _mockHasher.Setup(h => h.Verify("password", "hash")).Returns(true);
            _mockEmailService.Setup(e => e.SendEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ThrowsAsync(new EmailDeliveryException("Provider unavailable"));
            var controller = new AuthController(context, _mockHasher.Object, _mockJwtProvider.Object, _mockEmailService.Object, _mockConfig.Object);
            var result = Assert.IsType<ObjectResult>(await controller.Login(new LoginRequestDto { Email = user.Email, Password = "password" }));
            Assert.Equal(503, result.StatusCode);
            Assert.Null(user.TempSessionId);
            Assert.Null(user.TwoFactorCode);
        }

        [Fact]
        public async Task ForgotPassword_UsesConfiguredOriginInsteadOfRequestHost()
        {
            await using var context = new AppDbContext(GetDbOptions(Guid.NewGuid().ToString()));
            context.Users.Add(new User { Email = "reset@example.test", IsActive = true });
            await context.SaveChangesAsync();
            var controller = new AuthController(context, _mockHasher.Object, _mockJwtProvider.Object, _mockEmailService.Object, _mockConfig.Object);
            controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
            controller.Request.Host = new HostString("untrusted.example.test");
            Assert.IsType<OkObjectResult>(await controller.ForgotPassword(new ForgotPasswordDto { Email = "reset@example.test" }));
            _mockEmailService.Verify(e => e.SendEmailAsync("reset@example.test", It.IsAny<string>(),
                It.Is<string>(body => body.Contains("https://docs.example.test/ResetPassword?") && !body.Contains("untrusted.example.test"))), Times.Once);
        }

        [Fact]
        public async Task Verify2FA_CorrectCode_ReturnsToken()
        {
            // 1. Arrange
            var dbName = Guid.NewGuid().ToString();
            using var context = new AppDbContext(GetDbOptions(dbName));
            var tempToken = Guid.NewGuid().ToString();
            var user = new User
            {
                Email = "test@example.com",
                TempSessionId = tempToken,
                TwoFactorCode = "123456",
                TwoFactorExpiry = DateTime.UtcNow.AddMinutes(5), // Chưa hết hạn
                Role = "Admin"
            };
            context.Users.Add(user);
            await context.SaveChangesAsync();

            // Mock tạo Token thành công
            _mockJwtProvider.Setup(j => j.GenerateToken(It.IsAny<User>())).Returns("fake-jwt-token");

            var controller = new AuthController(context, _mockHasher.Object, _mockJwtProvider.Object, _mockEmailService.Object, _mockConfig.Object);

            // 2. Act
            var result = await controller.VerifyTwoFactor(new Login2FADto { TempToken = tempToken, Code = "123456" });

            // 3. Assert
            var okResult = Assert.IsType<OkObjectResult>(result);
            dynamic value = okResult.Value;
            Assert.Equal("fake-jwt-token", (string)value.GetType().GetProperty("Token").GetValue(value, null));

            // Kiểm tra DB đã xóa thông tin 2FA chưa (bảo mật)
            var updatedUser = await context.Users.FirstAsync();
            Assert.Null(updatedUser.TwoFactorCode);
            Assert.Null(updatedUser.TempSessionId);
        }

        [Fact]
        public async Task Verify2FA_WrongCode_ReturnsBadRequest()
        {
            // 1. Arrange
            var dbName = Guid.NewGuid().ToString();
            using var context = new AppDbContext(GetDbOptions(dbName));
            var tempToken = Guid.NewGuid().ToString();
            context.Users.Add(new User
            {
                TempSessionId = tempToken,
                TwoFactorCode = "123456",
                TwoFactorExpiry = DateTime.UtcNow.AddMinutes(5)
            });
            await context.SaveChangesAsync();

            var controller = new AuthController(context, _mockHasher.Object, _mockJwtProvider.Object, _mockEmailService.Object, _mockConfig.Object);

            // 2. Act (Nhập mã sai 999999)
            var result = await controller.VerifyTwoFactor(new Login2FADto { TempToken = tempToken, Code = "999999" });

            // 3. Assert
            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal("Mã xác thực không đúng.", badRequest.Value);
        }

        [Fact]
        public async Task Verify2FA_ExpiredCode_ReturnsBadRequest()
        {
            // 1. Arrange
            var dbName = Guid.NewGuid().ToString();
            using var context = new AppDbContext(GetDbOptions(dbName));
            var tempToken = Guid.NewGuid().ToString();
            context.Users.Add(new User
            {
                TempSessionId = tempToken,
                TwoFactorCode = "123456",
                TwoFactorExpiry = DateTime.UtcNow.AddMinutes(-1) // Đã hết hạn 1 phút trước
            });
            await context.SaveChangesAsync();

            var controller = new AuthController(context, _mockHasher.Object, _mockJwtProvider.Object, _mockEmailService.Object, _mockConfig.Object);

            // 2. Act
            var result = await controller.VerifyTwoFactor(new Login2FADto { TempToken = tempToken, Code = "123456" });

            // 3. Assert
            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Contains("hết hạn", badRequest.Value.ToString());
        }

        // ==========================================
        // TEST REGISTER
        // ==========================================

        [Fact]
        public async Task Register_NewUser_Success()
        {
            // 1. Arrange
            var dbName = Guid.NewGuid().ToString();
            using var context = new AppDbContext(GetDbOptions(dbName));
            // Thêm department để fallback
            context.Departments.Add(new Department { Id = 1, Name = "IT" });
            await context.SaveChangesAsync();

            _mockHasher.Setup(h => h.Hash(It.IsAny<string>())).Returns("hashed_pass");

            var controller = new AuthController(context, _mockHasher.Object, _mockJwtProvider.Object, _mockEmailService.Object, _mockConfig.Object);
            var req = new RegisterRequestDto { Email = "new@test.com", FullName = "New User", Password = "123", Department = "IT" };

            // 2. Act
            var result = await controller.Register(req);

            // 3. Assert
            Assert.IsType<OkObjectResult>(result);
            var user = await context.Users.FirstOrDefaultAsync(u => u.Email == "new@test.com");
            Assert.NotNull(user);
            Assert.Equal("hashed_pass", user.PasswordHash);
            Assert.False(user.IsActive); // Mặc định chưa kích hoạt
        }

        [Fact]
        public async Task Register_ExistingEmail_ReturnsBadRequest()
        {
            // 1. Arrange
            var dbName = Guid.NewGuid().ToString();
            using var context = new AppDbContext(GetDbOptions(dbName));
            context.Users.Add(new User { Email = "exist@test.com" });
            await context.SaveChangesAsync();

            var controller = new AuthController(context, _mockHasher.Object, _mockJwtProvider.Object, _mockEmailService.Object, _mockConfig.Object);

            // 2. Act
            var result = await controller.Register(new RegisterRequestDto { Email = "exist@test.com", Password = "123" });

            // 3. Assert
            var badRequest = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal("Email đã tồn tại", badRequest.Value);
        }

        // ==========================================
        // TEST FORGOT & RESET PASSWORD
        // ==========================================

        [Fact]
        public async Task ForgotPassword_ValidEmail_SendsLink()
        {
            // 1. Arrange
            var dbName = Guid.NewGuid().ToString();
            using var context = new AppDbContext(GetDbOptions(dbName));
            var user = new User { Email = "forgot@test.com", IsActive = true };
            context.Users.Add(user);
            await context.SaveChangesAsync();

            var controller = new AuthController(context, _mockHasher.Object, _mockJwtProvider.Object, _mockEmailService.Object, _mockConfig.Object);

            // Giả lập HttpContext cho Request.Scheme
            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            };
            controller.Request.Scheme = "http";
            controller.Request.Host = new HostString("localhost");

            // 2. Act
            var result = await controller.ForgotPassword(new ForgotPasswordDto { Email = "forgot@test.com" });

            // 3. Assert
            Assert.IsType<OkObjectResult>(result);

            // Kiểm tra Token reset đã được sinh ra trong DB
            var dbUser = await context.Users.FirstAsync();
            Assert.NotNull(dbUser.PasswordResetToken);
            Assert.NotNull(dbUser.PasswordResetTokenExpires);

            // Verify email sent
            _mockEmailService.Verify(x => x.SendEmailAsync("forgot@test.com", It.IsAny<string>(), It.IsAny<string>()), Times.Once);
        }

        [Fact]
        public async Task ResetPassword_ValidToken_UpdatesPassword()
        {
            // 1. Arrange
            var dbName = Guid.NewGuid().ToString();
            using var context = new AppDbContext(GetDbOptions(dbName));
            var token = "valid-token";
            context.Users.Add(new User
            {
                Email = "reset@test.com",
                PasswordResetToken = token,
                PasswordResetTokenExpires = DateTime.UtcNow.AddMinutes(15), // Còn hạn
                PasswordHash = "old_hash"
            });
            await context.SaveChangesAsync();

            _mockHasher.Setup(h => h.Hash("new_pass")).Returns("new_hash");
            var controller = new AuthController(context, _mockHasher.Object, _mockJwtProvider.Object, _mockEmailService.Object, _mockConfig.Object);

            // 2. Act
            var result = await controller.ResetPassword(new ResetPasswordDto
            {
                Email = "reset@test.com",
                Token = token,
                NewPassword = "new_pass"
            });

            // 3. Assert
            Assert.IsType<OkObjectResult>(result);

            var user = await context.Users.FirstAsync();
            Assert.Equal("new_hash", user.PasswordHash); // Password đã đổi
            Assert.Null(user.PasswordResetToken); // Token đã bị xóa
        }
    }
}
