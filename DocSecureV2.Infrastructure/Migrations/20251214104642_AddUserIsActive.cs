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
            // No-op: cột IsActive đã được tạo trong InitialCreate, migration này bị trùng.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // No-op: xem ghi chú ở Up().
        }
    }
}