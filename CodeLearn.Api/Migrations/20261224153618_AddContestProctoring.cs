using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CodeLearn.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddContestProctoring : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MaxViolations",
                table: "contests",
                type: "integer",
                nullable: false,
                defaultValue: 3);

            migrationBuilder.AddColumn<bool>(
                name: "RequireProctoring",
                table: "contests",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsLocked",
                table: "contest_participants",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "LockReason",
                table: "contest_participants",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LockedAt",
                table: "contest_participants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UnlockedAt",
                table: "contest_participants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "UnlockedBy",
                table: "contest_participants",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ViolationCount",
                table: "contest_participants",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "contest_violation_logs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ContestId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ViolationType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Details = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contest_violation_logs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_contest_violation_logs_contests_ContestId",
                        column: x => x.ContestId,
                        principalTable: "contests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_contests_max_violations_positive",
                table: "contests",
                sql: "\"MaxViolations\" >= 1");

            migrationBuilder.AddCheckConstraint(
                name: "ck_contest_participants_violations_non_negative",
                table: "contest_participants",
                sql: "\"ViolationCount\" >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_contest_violation_logs_ContestId_UserId_CreatedAt",
                table: "contest_violation_logs",
                columns: new[] { "ContestId", "UserId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "contest_violation_logs");

            migrationBuilder.DropCheckConstraint(
                name: "ck_contests_max_violations_positive",
                table: "contests");

            migrationBuilder.DropCheckConstraint(
                name: "ck_contest_participants_violations_non_negative",
                table: "contest_participants");

            migrationBuilder.DropColumn(
                name: "MaxViolations",
                table: "contests");

            migrationBuilder.DropColumn(
                name: "RequireProctoring",
                table: "contests");

            migrationBuilder.DropColumn(
                name: "IsLocked",
                table: "contest_participants");

            migrationBuilder.DropColumn(
                name: "LockReason",
                table: "contest_participants");

            migrationBuilder.DropColumn(
                name: "LockedAt",
                table: "contest_participants");

            migrationBuilder.DropColumn(
                name: "UnlockedAt",
                table: "contest_participants");

            migrationBuilder.DropColumn(
                name: "UnlockedBy",
                table: "contest_participants");

            migrationBuilder.DropColumn(
                name: "ViolationCount",
                table: "contest_participants");
        }
    }
}
