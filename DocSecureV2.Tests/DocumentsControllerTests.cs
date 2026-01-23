using DocSecureV2.API.Controllers;
using DocSecureV2.Application.DTOs;
using DocSecureV2.Application.Interfaces;
using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using DocSecureV2.Infrastructure.AI;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;
using Microsoft.Extensions.Caching.Distributed;

namespace DocSecureV2.Tests
{
    public class DocumentsControllerTests
    {
        private readonly Mock<ICurrentUserService> _mockUserService;
        private readonly Mock<IFileStorageService> _mockFileStorage;
        private readonly Mock<ILogger<DocumentsController>> _mockLogger;
        private readonly Mock<IAiService> _mockAiService;
        private readonly Mock<IDistributedCache> _mockCache;
        private readonly AppDbContext _dbContext;

        public DocumentsControllerTests()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;
            _dbContext = new AppDbContext(options);

            _mockUserService = new Mock<ICurrentUserService>();
            _mockFileStorage = new Mock<IFileStorageService>();
            _mockLogger = new Mock<ILogger<DocumentsController>>();
            _mockAiService = new Mock<IAiService>();
            _mockCache = new Mock<IDistributedCache>();
        }

        // --- 1. TEST CREATE (ĐÃ FIX LỖI 1 & 2: THÊM ContentType CHO FILE MOCK) ---

        [Fact]
        public async Task Create_ValidData_ReturnsOk()
        {
            // Arrange
            var userId = Guid.NewGuid();
            _mockUserService.Setup(s => s.UserId).Returns(userId.ToString());
            _mockUserService.Setup(s => s.DepartmentId).Returns("1");

            var fileMock = new Mock<IFormFile>();
            fileMock.Setup(f => f.Length).Returns(100);
            fileMock.Setup(f => f.FileName).Returns("test.pdf");
            // --- FIX: Thêm Setup ContentType ---
            fileMock.Setup(f => f.ContentType).Returns("application/pdf");
            fileMock.Setup(f => f.OpenReadStream()).Returns(new MemoryStream());

            _mockFileStorage.Setup(x => x.UploadFileAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>()))
                            .ReturnsAsync("minio_path_123");

            _dbContext.Users.Add(new User { Id = userId, DepartmentId = 1, Role = "Staff" });
            await _dbContext.SaveChangesAsync();

            var controller = CreateControllerWithUser(userId, "Staff");
            var dto = new CreateDocumentDto
            {
                Title = "New Doc",
                File = fileMock.Object,
                FolderId = 1,
                Status = "Draft"
            };

            // Act
            var result = await controller.Create(dto);

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(result);
            var docInDb = await _dbContext.Documents.FirstOrDefaultAsync(d => d.Title == "New Doc");
            Assert.NotNull(docInDb);
            // Các trường bắt buộc đã được điền
            Assert.Equal("minio_path_123", docInDb.MinioObjectName);
            Assert.Equal("application/pdf", docInDb.ContentType);
        }

        [Fact]
        public async Task Create_AdminWithSpecificDept_OverridesUserDept()
        {
            var adminId = Guid.NewGuid();
            _dbContext.Users.Add(new User { Id = adminId, DepartmentId = 1, Role = "Admin" });
            _dbContext.Departments.Add(new Department { Id = 2, Name = "HR" });
            await _dbContext.SaveChangesAsync();

            _mockUserService.Setup(s => s.UserId).Returns(adminId.ToString());
            var controller = CreateControllerWithUser(adminId, "Admin");

            var fileMock = new Mock<IFormFile>();
            fileMock.Setup(f => f.Length).Returns(100);
            fileMock.Setup(f => f.FileName).Returns("admin_doc.pdf");
            // --- FIX: Thêm Setup ContentType ---
            fileMock.Setup(f => f.ContentType).Returns("application/pdf");
            fileMock.Setup(f => f.OpenReadStream()).Returns(new MemoryStream());
            _mockFileStorage.Setup(x => x.UploadFileAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>()))
                            .ReturnsAsync("minio_path_admin");

            // Act
            var result = await controller.Create(new CreateDocumentDto
            {
                Title = "Admin Doc",
                File = fileMock.Object,
                Department = "HR"
            });

            // Assert
            var doc = await _dbContext.Documents.FirstOrDefaultAsync(d => d.Title == "Admin Doc");
            Assert.NotNull(doc);
            Assert.Equal(2, doc.DepartmentId);
        }

        // --- 2. TEST DELETE (ĐÃ FIX LỖI 3: ASSERT StatusCodeResult) ---

        [Fact]
        public async Task Delete_UserRole_ReturnsForbidden()
        {
            var userId = Guid.NewGuid();
            var docId = Guid.NewGuid();
            // Thêm các trường bắt buộc để DB không lỗi
            _dbContext.Documents.Add(new Document { Id = docId, CreatedBy = userId, Title = "Test", MinioObjectName = "a", ContentType = "b" });
            await _dbContext.SaveChangesAsync();

            var controller = CreateControllerWithUser(userId, "Staff");

            // Act
            var result = await controller.Delete(docId);

            // Assert
            // --- FIX: Đổi ObjectResult thành StatusCodeResult ---
            var statusResult = Assert.IsType<StatusCodeResult>(result);
            Assert.Equal(403, statusResult.StatusCode);
        }

        [Fact]
        public async Task Delete_AdminRole_ReturnsOk()
        {
            var adminId = Guid.NewGuid();
            var docId = Guid.NewGuid();
            _dbContext.Documents.Add(new Document { Id = docId, Title = "To Delete", MinioObjectName = "a", ContentType = "b" });
            await _dbContext.SaveChangesAsync();

            var controller = CreateControllerWithUser(adminId, "Admin");

            // Act
            var result = await controller.Delete(docId);

            // Assert
            Assert.IsType<OkObjectResult>(result);
            Assert.Null(await _dbContext.Documents.FindAsync(docId));
        }

        // --- 3. TEST SHARE ---

        [Fact]
        public async Task Share_OwnerMovedDept_ReturnsForbidden()
        {
            var userId = Guid.NewGuid();
            var docId = Guid.NewGuid();

            _dbContext.Users.Add(new User { Id = userId, DepartmentId = 2 });
            _dbContext.Documents.Add(new Document { Id = docId, CreatedBy = userId, DepartmentId = 1, Title = "A", MinioObjectName = "B", ContentType = "C" });
            await _dbContext.SaveChangesAsync();

            _mockUserService.Setup(s => s.UserId).Returns(userId.ToString());
            var controller = CreateControllerWithUser(userId, "Staff");

            var result = await controller.ShareDocument(new ShareDocumentDto
            {
                DocumentId = docId,
                DepartmentIds = new List<int> { 3 }
            });

            var statusResult = Assert.IsType<ObjectResult>(result); // Share trả về ObjectResult (có message)
            Assert.Equal(403, statusResult.StatusCode);
        }

        // --- 4. TEST DOWNLOAD ---
        [Fact]
        public async Task Download_SharedDocument_ReturnsUrl()
        {
            var userId = Guid.NewGuid();
            var docId = Guid.NewGuid();

            _dbContext.Users.Add(new User { Id = userId, DepartmentId = 2 });
            _dbContext.Documents.Add(new Document { Id = docId, DepartmentId = 1, Status = "Published", MinioObjectName = "file.pdf", Title = "A", ContentType = "B" });
            _dbContext.DocumentShares.Add(new DocumentShare { DocumentId = docId, DepartmentId = 2 });
            await _dbContext.SaveChangesAsync();

            _mockUserService.Setup(s => s.UserId).Returns(userId.ToString());
            _mockFileStorage.Setup(f => f.GetPresignedUrlAsync("file.pdf", true)).ReturnsAsync("http://minio/link");

            var controller = CreateControllerWithUser(userId, "Staff");

            var result = await controller.GetDownloadLink(docId);
            var okResult = Assert.IsType<OkObjectResult>(result);
        }

        // --- 5. TEST AI ---
        [Fact]
        public async Task Analyze_NewDocument_CallsAiServiceAndSaves()
        {
            var docId = Guid.NewGuid();
            _dbContext.Documents.Add(new Document { Id = docId, Title = "Hợp đồng", ContentType = "application/pdf", IsAnalyzed = false, MinioObjectName = "abc" });
            await _dbContext.SaveChangesAsync();

            _mockFileStorage.Setup(f => f.GetFileStreamAsync(It.IsAny<string>())).ReturnsAsync(new MemoryStream());
            _mockAiService.Setup(a => a.AnalyzeContentAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>()))
                          .ReturnsAsync("AI Summary Result");

            var controller = CreateControllerWithUser(Guid.NewGuid(), "Staff");

            var result = await controller.AnalyzeDocument(docId);

            var okResult = Assert.IsType<OkObjectResult>(result);
            var docInDb = await _dbContext.Documents.FindAsync(docId);
            Assert.True(docInDb.IsAnalyzed);
            Assert.Equal("AI Summary Result", docInDb.Summary);
        }

        // --- Helper ---
        private DocumentsController CreateControllerWithUser(Guid userId, string role)
        {
            var controller = new DocumentsController(
                _dbContext,
                _mockUserService.Object,
                _mockFileStorage.Object,
                _mockLogger.Object,
                _mockAiService.Object,
                _mockCache.Object
            );

            var user = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Role, role)
            }, "mock"));

            controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user } };
            return controller;
        }
    }
}