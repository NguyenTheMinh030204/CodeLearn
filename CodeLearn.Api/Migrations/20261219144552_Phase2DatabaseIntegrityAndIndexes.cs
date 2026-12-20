using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CodeLearn.Api.Migrations
{
    /// <inheritdoc />
    public partial class Phase2DatabaseIntegrityAndIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_user_solved_problems_submissions_first_accepted_submission_~",
                table: "user_solved_problems");

            migrationBuilder.DropIndex(
                name: "IX_submissions_user_id",
                table: "submissions");

            migrationBuilder.DropIndex(
                name: "IX_courses_code",
                table: "courses");

            migrationBuilder.DropIndex(
                name: "IX_courses_slug",
                table: "courses");

            migrationBuilder.DropIndex(
                name: "IX_ai_usage_logs_user_id",
                table: "ai_usage_logs");

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "users",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AlterColumn<Guid>(
                name: "first_accepted_submission_id",
                table: "user_solved_problems",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "submissions",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "roadmaps",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "problems",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "lessons",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "courses",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "course_reviews",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "contests",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "chapters",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateIndex(
                name: "IX_submissions_status_submitted_at",
                table: "submissions",
                columns: new[] { "status", "submitted_at" });

            migrationBuilder.CreateIndex(
                name: "IX_submissions_submitted_at",
                table: "submissions",
                column: "submitted_at");

            migrationBuilder.CreateIndex(
                name: "IX_submissions_user_id_problem_id_status",
                table: "submissions",
                columns: new[] { "user_id", "problem_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_submissions_user_id_submitted_at",
                table: "submissions",
                columns: new[] { "user_id", "submitted_at" });

            migrationBuilder.CreateIndex(
                name: "IX_programming_languages_judge0_language_id",
                table: "programming_languages",
                column: "judge0_language_id",
                unique: true,
                filter: "judge0_language_id > 0");

            migrationBuilder.CreateIndex(
                name: "IX_problems_is_published_lesson_id",
                table: "problems",
                columns: new[] { "is_published", "lesson_id" });

            migrationBuilder.CreateIndex(
                name: "IX_lesson_progresses_user_id_is_completed_completed_at",
                table: "lesson_progresses",
                columns: new[] { "user_id", "is_completed", "completed_at" });

            migrationBuilder.CreateIndex(
                name: "IX_courses_code",
                table: "courses",
                column: "code",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_courses_is_published_deleted_at",
                table: "courses",
                columns: new[] { "is_published", "deleted_at" });

            migrationBuilder.CreateIndex(
                name: "IX_courses_slug",
                table: "courses",
                column: "slug",
                unique: true,
                filter: "deleted_at IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_contests_penalty_non_negative",
                table: "contests",
                sql: "\"PenaltyMinutes\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_contests_time_range",
                table: "contests",
                sql: "\"EndAt\" > \"StartAt\"");

            migrationBuilder.CreateIndex(
                name: "IX_contest_problems_ContestId_Label",
                table: "contest_problems",
                columns: new[] { "ContestId", "Label" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_contest_problems_points_non_negative",
                table: "contest_problems",
                sql: "\"Points\" >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_ai_usage_logs_user_id_created_at",
                table: "ai_usage_logs",
                columns: new[] { "user_id", "created_at" });

            migrationBuilder.AddForeignKey(
                name: "FK_user_solved_problems_submissions_first_accepted_submission_~",
                table: "user_solved_problems",
                column: "first_accepted_submission_id",
                principalTable: "submissions",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_user_solved_problems_submissions_first_accepted_submission_~",
                table: "user_solved_problems");

            migrationBuilder.DropIndex(
                name: "IX_submissions_status_submitted_at",
                table: "submissions");

            migrationBuilder.DropIndex(
                name: "IX_submissions_submitted_at",
                table: "submissions");

            migrationBuilder.DropIndex(
                name: "IX_submissions_user_id_problem_id_status",
                table: "submissions");

            migrationBuilder.DropIndex(
                name: "IX_submissions_user_id_submitted_at",
                table: "submissions");

            migrationBuilder.DropIndex(
                name: "IX_programming_languages_judge0_language_id",
                table: "programming_languages");

            migrationBuilder.DropIndex(
                name: "IX_problems_is_published_lesson_id",
                table: "problems");

            migrationBuilder.DropIndex(
                name: "IX_lesson_progresses_user_id_is_completed_completed_at",
                table: "lesson_progresses");

            migrationBuilder.DropIndex(
                name: "IX_courses_code",
                table: "courses");

            migrationBuilder.DropIndex(
                name: "IX_courses_is_published_deleted_at",
                table: "courses");

            migrationBuilder.DropIndex(
                name: "IX_courses_slug",
                table: "courses");

            migrationBuilder.DropCheckConstraint(
                name: "ck_contests_penalty_non_negative",
                table: "contests");

            migrationBuilder.DropCheckConstraint(
                name: "ck_contests_time_range",
                table: "contests");

            migrationBuilder.DropIndex(
                name: "IX_contest_problems_ContestId_Label",
                table: "contest_problems");

            migrationBuilder.DropCheckConstraint(
                name: "ck_contest_problems_points_non_negative",
                table: "contest_problems");

            migrationBuilder.DropIndex(
                name: "IX_ai_usage_logs_user_id_created_at",
                table: "ai_usage_logs");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "users");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "submissions");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "roadmaps");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "problems");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "lessons");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "courses");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "course_reviews");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "contests");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "chapters");

            migrationBuilder.AlterColumn<Guid>(
                name: "first_accepted_submission_id",
                table: "user_solved_problems",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_submissions_user_id",
                table: "submissions",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_courses_code",
                table: "courses",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_courses_slug",
                table: "courses",
                column: "slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ai_usage_logs_user_id",
                table: "ai_usage_logs",
                column: "user_id");

            migrationBuilder.AddForeignKey(
                name: "FK_user_solved_problems_submissions_first_accepted_submission_~",
                table: "user_solved_problems",
                column: "first_accepted_submission_id",
                principalTable: "submissions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
