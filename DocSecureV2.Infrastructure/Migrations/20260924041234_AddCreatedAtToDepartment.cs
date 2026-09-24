using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DocSecureV2.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCreatedAtToDepartment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAt",
                table: "Departments",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "Departments");
        }
    }
}
