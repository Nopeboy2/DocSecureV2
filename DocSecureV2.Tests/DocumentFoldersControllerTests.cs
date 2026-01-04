using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

using DocSecureV2.API.Controllers;
using DocSecureV2.Application.Interfaces;
using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;

namespace DocSecureV2.Tests
{
    public class DocumentFoldersControllerTests
    {
        private readonly Mock<ICurrentUserService> _mockCurrentUserService;

        public DocumentFoldersControllerTests()
        {
            _mockCurrentUserService = new Mock<ICurrentUserService>();
        }

        private DbContextOptions<AppDbContext> GetDbOptions(string dbName)
        {
            return new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName: dbName)
                .Options;
        }

        private void SetupControllerUser(DocumentFoldersController controller, Guid userId, string role = "User")
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()), // Claim lưu string
                new Claim(ClaimTypes.Name, "Test User"),
                new Claim(ClaimTypes.Role, role)
            };
            var identity = new ClaimsIdentity(claims, "TestAuth");
            var principal = new ClaimsPrincipal(identity);

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = principal }
            };
        }

        [Fact]
        public async Task GetAll_Returns_Correct_Pagination_Data()
        {
            // 1. Arrange
            var dbName = Guid.NewGuid().ToString();
            var options = GetDbOptions(dbName);
            var userId = Guid.NewGuid();

            // Seed Data
            using (var context = new AppDbContext(options))
            {
                context.Departments.Add(new Department { Id = 1, Name = "IT Dept", Code = "IT" });

                // --- FIX LỖI Ở ĐÂY ---
                // Bỏ UserName, Gán Id trực tiếp bằng Guid
                context.Users.Add(new User
                {
                    Id = userId, // Guid
                    FullName = "Admin",
                    Email = "admin@test.com"
                });

                var folders = new List<DocumentFolder>();
                for (int i = 1; i <= 15; i++)
                {
                    folders.Add(new DocumentFolder
                    {
                        Id = i,
                        Name = $"Folder {i}",
                        Code = $"F{i}",
                        CreatedAt = DateTime.UtcNow.AddMinutes(-i),
                        CreatedBy = userId, // Guid khớp với User.Id
                        DepartmentId = 1
                    });
                }
                context.DocumentFolders.AddRange(folders);
                await context.SaveChangesAsync();
            }

            // 2. Act
            using (var context = new AppDbContext(options))
            {
                var controller = new DocumentFoldersController(context, _mockCurrentUserService.Object);

                var result = await controller.GetAll(null, page: 1, pageSize: 10);

                // 3. Assert
                var okResult = Assert.IsType<OkObjectResult>(result);
                dynamic response = okResult.Value;

                var data = (IEnumerable<object>)response.GetType().GetProperty("Data").GetValue(response, null);
                var meta = response.GetType().GetProperty("Meta").GetValue(response, null);
                var totalRecords = (int)meta.GetType().GetProperty("TotalRecords").GetValue(meta, null);

                Assert.Equal(15, totalRecords);
                Assert.Equal(10, data.Count());
            }
        }

        [Fact]
        public async Task GetAll_Search_Returns_Filtered_Data()
        {
            // 1. Arrange
            var dbName = Guid.NewGuid().ToString();
            var options = GetDbOptions(dbName);
            var userId = Guid.NewGuid();

            using (var context = new AppDbContext(options))
            {
                context.Departments.Add(new Department { Id = 1, Name = "Finance", Code = "FIN" });

                // --- FIX LỖI ---
                context.Users.Add(new User
                {
                    Id = userId, // Guid
                    FullName = "Accountant",
                    Email = "acc@test.com"
                });

                context.DocumentFolders.Add(new DocumentFolder { Id = 1, Name = "Ke toan nam 2024", Code = "KT24", DepartmentId = 1, CreatedBy = userId });
                context.DocumentFolders.Add(new DocumentFolder { Id = 2, Name = "Nhan su nam 2024", Code = "NS24", DepartmentId = 1, CreatedBy = userId });
                context.DocumentFolders.Add(new DocumentFolder { Id = 3, Name = "Tai chinh", Code = "TC", DepartmentId = 1, CreatedBy = userId });
                await context.SaveChangesAsync();
            }

            // 2. Act
            using (var context = new AppDbContext(options))
            {
                var controller = new DocumentFoldersController(context, _mockCurrentUserService.Object);
                var result = await controller.GetAll("toan", 1, 10);

                // 3. Assert
                var okResult = Assert.IsType<OkObjectResult>(result);
                dynamic response = okResult.Value;
                var data = (IEnumerable<object>)response.GetType().GetProperty("Data").GetValue(response, null);

                Assert.Single(data);
            }
        }

        [Fact]
        public async Task Create_ValidFolder_ReturnsOk()
        {
            var dbName = Guid.NewGuid().ToString();
            var options = GetDbOptions(dbName);
            var userId = Guid.NewGuid();
            var deptId = 1;

            using (var context = new AppDbContext(options))
            {
                context.Departments.Add(new Department { Id = deptId, Name = "IT Dept", Code = "IT" });
                await context.SaveChangesAsync();
            }

            using (var context = new AppDbContext(options))
            {
                _mockCurrentUserService.Setup(x => x.UserId).Returns(userId.ToString());
                _mockCurrentUserService.Setup(x => x.DepartmentId).Returns(deptId.ToString());

                var controller = new DocumentFoldersController(context, _mockCurrentUserService.Object);
                SetupControllerUser(controller, userId);

                var newFolder = new DocumentFolder { Name = "New Project X" };

                var result = await controller.Create(newFolder);

                var okResult = Assert.IsType<OkObjectResult>(result);
                dynamic response = okResult.Value;
                var folder = (DocumentFolder)response.GetType().GetProperty("Folder").GetValue(response, null);

                Assert.Equal("New Project X", folder.Name);
                Assert.Equal(deptId, folder.DepartmentId);
                Assert.Equal(userId, folder.CreatedBy);
            }
        }

        [Fact]
        public async Task Update_Owner_Can_Update_Folder()
        {
            var dbName = Guid.NewGuid().ToString();
            var options = GetDbOptions(dbName);
            var userId = Guid.NewGuid();
            var folderId = 100;

            using (var context = new AppDbContext(options))
            {
                context.DocumentFolders.Add(new DocumentFolder
                {
                    Id = folderId,
                    Name = "Old Name",
                    CreatedBy = userId,
                    DepartmentId = 1
                });
                await context.SaveChangesAsync();
            }

            using (var context = new AppDbContext(options))
            {
                _mockCurrentUserService.Setup(x => x.UserId).Returns(userId.ToString());

                var controller = new DocumentFoldersController(context, _mockCurrentUserService.Object);
                SetupControllerUser(controller, userId);

                var updateReq = new DocumentFolder { Id = folderId, Name = "New Name", Description = "Updated" };

                var result = await controller.Update(folderId, updateReq);

                Assert.IsType<OkObjectResult>(result);
                var updatedFolder = await context.DocumentFolders.FindAsync(folderId);
                Assert.Equal("New Name", updatedFolder.Name);
            }
        }

        [Fact]
        public async Task Delete_Admin_Can_Delete_Folder()
        {
            var dbName = Guid.NewGuid().ToString();
            var options = GetDbOptions(dbName);
            var folderId = 50;

            using (var context = new AppDbContext(options))
            {
                context.DocumentFolders.Add(new DocumentFolder
                {
                    Id = folderId,
                    Name = "To Delete",
                    DepartmentId = 1
                });
                await context.SaveChangesAsync();
            }

            using (var context = new AppDbContext(options))
            {
                var controller = new DocumentFoldersController(context, _mockCurrentUserService.Object);
                SetupControllerUser(controller, Guid.NewGuid(), "Admin");

                var result = await controller.Delete(folderId);

                Assert.IsType<OkObjectResult>(result);
                var deletedFolder = await context.DocumentFolders.FindAsync(folderId);
                Assert.Null(deletedFolder);
            }
        }
    }
}