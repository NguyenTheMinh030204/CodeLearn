using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CodeLearn.Api.Migrations
{
    /// <inheritdoc />
    public partial class ExpandProblemTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE problems DROP CONSTRAINT IF EXISTS ck_problems_type;");

            migrationBuilder.AddCheckConstraint(
                name: "ck_problems_type",
                table: "problems",
                sql: "problem_type IN ('Algorithm', 'DatabaseSQL', 'ShellScript', 'FrontendLogic', 'FrontendUI', 'OOP', 'DebugFix', 'ApiBackend')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE problems DROP CONSTRAINT IF EXISTS ck_problems_type;");

            migrationBuilder.AddCheckConstraint(
                name: "ck_problems_type",
                table: "problems",
                sql: "problem_type IN ('Algorithm', 'DatabaseSQL', 'ShellScript', 'FrontendLogic')");
        }
    }
}
