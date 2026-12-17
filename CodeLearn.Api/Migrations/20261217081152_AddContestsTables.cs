using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CodeLearn.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddContestsTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ContestId",
                table: "submissions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "contests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    StartAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PenaltyMinutes = table.Column<int>(type: "integer", nullable: false, defaultValue: 20),
                    IsPublished = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_contests_users_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "contest_participants",
                columns: table => new
                {
                    ContestId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RegisteredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contest_participants", x => new { x.ContestId, x.UserId });
                    table.ForeignKey(
                        name: "FK_contest_participants_contests_ContestId",
                        column: x => x.ContestId,
                        principalTable: "contests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_contest_participants_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "contest_problems",
                columns: table => new
                {
                    ContestId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProblemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Label = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    OrderIndex = table.Column<int>(type: "integer", nullable: false),
                    Points = table.Column<int>(type: "integer", nullable: false, defaultValue: 100)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_contest_problems", x => new { x.ContestId, x.ProblemId });
                    table.ForeignKey(
                        name: "FK_contest_problems_contests_ContestId",
                        column: x => x.ContestId,
                        principalTable: "contests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_contest_problems_problems_ProblemId",
                        column: x => x.ProblemId,
                        principalTable: "problems",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_submissions_ContestId",
                table: "submissions",
                column: "ContestId");

            migrationBuilder.CreateIndex(
                name: "IX_contest_participants_UserId",
                table: "contest_participants",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_contest_problems_ContestId_OrderIndex",
                table: "contest_problems",
                columns: new[] { "ContestId", "OrderIndex" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_contest_problems_ProblemId",
                table: "contest_problems",
                column: "ProblemId");

            migrationBuilder.CreateIndex(
                name: "IX_contests_Code",
                table: "contests",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_contests_CreatedBy",
                table: "contests",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_contests_IsPublished_StartAt_EndAt",
                table: "contests",
                columns: new[] { "IsPublished", "StartAt", "EndAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_submissions_contests_ContestId",
                table: "submissions",
                column: "ContestId",
                principalTable: "contests",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_submissions_contests_ContestId",
                table: "submissions");

            migrationBuilder.DropTable(
                name: "contest_participants");

            migrationBuilder.DropTable(
                name: "contest_problems");

            migrationBuilder.DropTable(
                name: "contests");

            migrationBuilder.DropIndex(
                name: "IX_submissions_ContestId",
                table: "submissions");

            migrationBuilder.DropColumn(
                name: "ContestId",
                table: "submissions");
        }
    }
}
