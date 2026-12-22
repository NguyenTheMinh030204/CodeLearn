using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CodeLearn.Api.Migrations
{
    /// <inheritdoc />
    public partial class RemoveCourseBookmarkTarget : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_user_bookmarks_target_type",
                table: "user_bookmarks");

            migrationBuilder.Sql("DELETE FROM user_bookmarks WHERE target_type = 'Course';");

            migrationBuilder.AddCheckConstraint(
                name: "ck_user_bookmarks_target_type",
                table: "user_bookmarks",
                sql: "target_type IN ('Lesson', 'Problem')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_user_bookmarks_target_type",
                table: "user_bookmarks");

            migrationBuilder.Sql("DELETE FROM user_bookmarks WHERE target_type = 'Course';");

            migrationBuilder.AddCheckConstraint(
                name: "ck_user_bookmarks_target_type",
                table: "user_bookmarks",
                sql: "target_type IN ('Course', 'Lesson', 'Problem')");
        }
    }
}
