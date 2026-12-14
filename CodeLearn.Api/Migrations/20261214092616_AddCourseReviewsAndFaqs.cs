using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CodeLearn.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddCourseReviewsAndFaqs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "admin_replied_at",
                table: "course_reviews",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "admin_replied_by",
                table: "course_reviews",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "admin_reply",
                table: "course_reviews",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "faq_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    question = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    answer = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    category = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    display_order = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    is_published = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_faq_items", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_course_reviews_admin_replied_by",
                table: "course_reviews",
                column: "admin_replied_by");

            migrationBuilder.AddForeignKey(
                name: "FK_course_reviews_users_admin_replied_by",
                table: "course_reviews",
                column: "admin_replied_by",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_course_reviews_users_admin_replied_by",
                table: "course_reviews");

            migrationBuilder.DropTable(
                name: "faq_items");

            migrationBuilder.DropIndex(
                name: "IX_course_reviews_admin_replied_by",
                table: "course_reviews");

            migrationBuilder.DropColumn(
                name: "admin_replied_at",
                table: "course_reviews");

            migrationBuilder.DropColumn(
                name: "admin_replied_by",
                table: "course_reviews");

            migrationBuilder.DropColumn(
                name: "admin_reply",
                table: "course_reviews");
        }
    }
}
