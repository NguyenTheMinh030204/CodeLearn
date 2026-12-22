using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CodeLearn.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddProblemScopeAndBackfill : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "solve_duration_seconds",
                table: "user_solved_problems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "scope",
                table: "problems",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Practice");

            migrationBuilder.CreateIndex(
                name: "IX_problems_is_published_scope",
                table: "problems",
                columns: new[] { "is_published", "scope" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_problems_scope",
                table: "problems",
                sql: "scope IN ('Practice', 'Lesson', 'Contest')");

            migrationBuilder.Sql("""
                UPDATE problems p
                SET lesson_id = l.id
                FROM lessons l
                WHERE l.problem_id = p.id
                  AND p.lesson_id IS NULL;

                UPDATE problems
                SET scope = 'Lesson'
                WHERE lesson_id IS NOT NULL
                   OR id IN (SELECT problem_id FROM lessons WHERE problem_id IS NOT NULL);

                UPDATE problems
                SET scope = 'Contest'
                WHERE id IN (SELECT "ProblemId" FROM contest_problems);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_problems_is_published_scope",
                table: "problems");

            migrationBuilder.DropCheckConstraint(
                name: "ck_problems_scope",
                table: "problems");

            migrationBuilder.DropColumn(
                name: "solve_duration_seconds",
                table: "user_solved_problems");

            migrationBuilder.DropColumn(
                name: "scope",
                table: "problems");
        }
    }
}
