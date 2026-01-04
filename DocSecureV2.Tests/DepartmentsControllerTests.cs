using DocSecureV2.API.Controllers;
using DocSecureV2.Domain.Entities;
using DocSecureV2.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;
using System.Reflection; // Cần thêm thư viện này
using System.Linq;

namespace DocSecureV2.Tests
{
    public class DepartmentsControllerTests
    {
        // --- HÀM HELPER ĐỂ FIX LỖI RUNTIMEBINDER ---
        // Hàm này dùng Reflection để lấy giá trị từ Anonymous Object
        private T GetProperty<T>(object obj, string propertyName)
        {
            if (obj == null) throw new ArgumentNullException(nameof(obj));
            var property = obj.GetType().GetProperty(propertyName);
            if (property == null) throw new ArgumentException($"Property '{propertyName}' not found on object type '{obj.GetType().Name}'");
            return (T)property.GetValue(obj);
        }

        private AppDbContext GetDatabaseContext()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;
            var databaseContext = new AppDbContext(options);
            databaseContext.Database.EnsureCreated();
            return databaseContext;
        }

        // ==========================================
        // 1. TEST CHỨC NĂNG GET ALL (PHÂN TRANG & TÌM KIẾM)
        // ==========================================

        [Fact]
        public async Task GetAll_Returns_Correct_Pagination_Data()
        {
            // Arrange
            var dbContext = GetDatabaseContext();
            for (int i = 1; i <= 15; i++)
            {
                dbContext.Departments.Add(new Department { Id = i, Name = $"Dept {i}", Code = $"D{i}" });
            }
            await dbContext.SaveChangesAsync();

            var controller = new DepartmentsController(dbContext);

            // Act
            var result = await controller.GetAll(null, 1, 10) as OkObjectResult;

            // Assert
            Assert.NotNull(result);
            Assert.Equal(200, result.StatusCode);

            // --- SỬA ĐOẠN NÀY: Dùng Helper thay vì dynamic ---
            var totalRecords = GetProperty<int>(result.Value, "TotalRecords");
            var totalPages = GetProperty<int>(result.Value, "TotalPages");
            var data = GetProperty<List<Department>>(result.Value, "Data");

            Assert.Equal(15, totalRecords);
            Assert.Equal(2, totalPages);
            Assert.Equal(10, data.Count);
        }

        [Fact]
        public async Task GetAll_Search_Returns_Filtered_Data()
        {
            // Arrange
            var dbContext = GetDatabaseContext();
            dbContext.Departments.Add(new Department { Id = 1, Name = "Ke Toan", Code = "KT" });
            dbContext.Departments.Add(new Department { Id = 2, Name = "Nhan Su", Code = "NS" });
            await dbContext.SaveChangesAsync();

            var controller = new DepartmentsController(dbContext);

            // Act
            var result = await controller.GetAll("Ke", 1, 10) as OkObjectResult;

            // Assert
            Assert.NotNull(result);

            // --- SỬA ĐOẠN NÀY ---
            var data = GetProperty<List<Department>>(result.Value, "Data");

            Assert.Single(data); // Chỉ được trả về 1 kết quả
            Assert.Equal("Ke Toan", data[0].Name);
        }

        // ==========================================
        // 2. TEST CHỨC NĂNG CREATE (THÊM MỚI)
        // ==========================================

        [Fact]
        public async Task Create_Returns_Ok_When_Valid()
        {
            // Arrange
            var dbContext = GetDatabaseContext();
            var controller = new DepartmentsController(dbContext);
            var newDept = new Department { Name = "IT Support" };

            // Act
            var result = await controller.Create(newDept) as OkObjectResult;

            // Assert
            Assert.NotNull(result);
            Assert.Equal(200, result.StatusCode);

            // Kiểm tra DB
            var deptInDb = await dbContext.Departments.FirstOrDefaultAsync(d => d.Name == "IT Support");
            Assert.NotNull(deptInDb);
            Assert.Equal("IT_SUPPORT", deptInDb.Code);
        }

        [Fact]
        public async Task Create_Returns_BadRequest_When_Name_Is_Duplicate()
        {
            // Arrange
            var dbContext = GetDatabaseContext();
            dbContext.Departments.Add(new Department { Name = "Marketing", Code = "MKT" });
            await dbContext.SaveChangesAsync();

            var controller = new DepartmentsController(dbContext);
            var duplicateDept = new Department { Name = "Marketing" };

            // Act
            var result = await controller.Create(duplicateDept) as BadRequestObjectResult;

            // Assert
            Assert.NotNull(result);
            Assert.Equal(400, result.StatusCode);
            Assert.Equal("Tên phòng ban đã tồn tại.", result.Value);
        }

        // ==========================================
        // 3. TEST CHỨC NĂNG UPDATE
        // ==========================================

        [Fact]
        public async Task Update_Returns_Ok_When_Valid()
        {
            // Arrange
            var dbContext = GetDatabaseContext();
            dbContext.Departments.Add(new Department { Id = 1, Name = "Old Name", Code = "OLD" });
            await dbContext.SaveChangesAsync();

            var controller = new DepartmentsController(dbContext);
            var updateInfo = new Department { Id = 1, Name = "New Name", Description = "Desc Updated" };

            // Act
            var result = await controller.Update(1, updateInfo) as OkObjectResult;

            // Assert
            Assert.Equal(200, result.StatusCode);
            var deptInDb = await dbContext.Departments.FindAsync(1);
            Assert.Equal("New Name", deptInDb.Name);
        }

        [Fact]
        public async Task Update_Returns_NotFound_When_Id_Not_Exist()
        {
            // Arrange
            var dbContext = GetDatabaseContext();
            var controller = new DepartmentsController(dbContext);
            var updateInfo = new Department { Id = 999, Name = "Ghost" };

            // Act
            var result = await controller.Update(999, updateInfo) as NotFoundObjectResult;

            // Assert
            Assert.Equal(404, result.StatusCode);
        }

        // ==========================================
        // 4. TEST CHỨC NĂNG DELETE
        // ==========================================

        [Fact]
        public async Task Delete_Returns_Ok_When_No_Constraints()
        {
            // Arrange
            var dbContext = GetDatabaseContext();
            dbContext.Departments.Add(new Department { Id = 1, Name = "Empty Dept" });
            await dbContext.SaveChangesAsync();

            var controller = new DepartmentsController(dbContext);

            // Act
            var result = await controller.Delete(1) as OkObjectResult;

            // Assert
            Assert.Equal(200, result.StatusCode);
            Assert.Null(await dbContext.Departments.FindAsync(1));
        }

        [Fact]
        public async Task Delete_Returns_BadRequest_When_Has_Users()
        {
            // Arrange
            var dbContext = GetDatabaseContext();
            dbContext.Departments.Add(new Department { Id = 1, Name = "Dept With User" });
            dbContext.Users.Add(new User { Id = Guid.NewGuid(), FullName = "User A", DepartmentId = 1 });
            await dbContext.SaveChangesAsync();

            var controller = new DepartmentsController(dbContext);

            // Act
            var result = await controller.Delete(1) as BadRequestObjectResult;

            // Assert
            Assert.NotNull(result);
            Assert.Equal(400, result.StatusCode);
            Assert.Equal("Không thể xóa: Đang có nhân viên thuộc phòng ban này.", result.Value);
        }
    }
}