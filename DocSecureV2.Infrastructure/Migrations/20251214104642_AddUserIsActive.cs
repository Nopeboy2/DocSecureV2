using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DocSecureV2.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddUserIsActive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Thêm cột IsActive vào bảng Users
            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "Users",
                type: "boolean", // PostgreSQL dùng 'boolean', SQL Server dùng 'bit'
                nullable: false,
                defaultValue: true); // Mặc định là True (Hoạt động)
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Xóa cột nếu Rollback
            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "Users");
        }
    }
}