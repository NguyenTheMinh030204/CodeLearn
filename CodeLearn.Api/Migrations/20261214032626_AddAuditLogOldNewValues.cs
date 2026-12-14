using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CodeLearn.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddAuditLogOldNewValues : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NewValue",
                table: "audit_logs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OldValue",
                table: "audit_logs",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NewValue",
                table: "audit_logs");

            migrationBuilder.DropColumn(
                name: "OldValue",
                table: "audit_logs");
        }
    }
}
