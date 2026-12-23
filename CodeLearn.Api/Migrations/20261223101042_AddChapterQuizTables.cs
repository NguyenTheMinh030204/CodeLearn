using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CodeLearn.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddChapterQuizTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE lessons DROP CONSTRAINT IF EXISTS ck_lessons_type;");

            migrationBuilder.AddColumn<int>(
                name: "pass_score_percent",
                table: "lessons",
                type: "integer",
                nullable: false,
                defaultValue: 80);

            migrationBuilder.AddColumn<int>(
                name: "quiz_question_count",
                table: "lessons",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "quiz_attempts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lesson_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false, defaultValue: "InProgress"),
                    question_ids_json = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    answers_json = table.Column<string>(type: "jsonb", nullable: true),
                    correct_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    total_questions = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    score_percent = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    is_passed = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()"),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_quiz_attempts", x => x.id);
                    table.CheckConstraint("ck_quiz_attempts_status", "status IN ('InProgress', 'Submitted')");
                    table.ForeignKey(
                        name: "FK_quiz_attempts_lessons_lesson_id",
                        column: x => x.lesson_id,
                        principalTable: "lessons",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_quiz_attempts_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "quiz_questions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    lesson_id = table.Column<Guid>(type: "uuid", nullable: false),
                    related_lesson_id = table.Column<Guid>(type: "uuid", nullable: true),
                    content_markdown = table.Column<string>(type: "text", nullable: false),
                    explanation = table.Column<string>(type: "text", nullable: true),
                    order_index = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "NOW()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_quiz_questions", x => x.id);
                    table.ForeignKey(
                        name: "FK_quiz_questions_lessons_lesson_id",
                        column: x => x.lesson_id,
                        principalTable: "lessons",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_quiz_questions_lessons_related_lesson_id",
                        column: x => x.related_lesson_id,
                        principalTable: "lessons",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "quiz_options",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    question_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content = table.Column<string>(type: "text", nullable: false),
                    is_correct = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    order_index = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_quiz_options", x => x.id);
                    table.ForeignKey(
                        name: "FK_quiz_options_quiz_questions_question_id",
                        column: x => x.question_id,
                        principalTable: "quiz_questions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_lessons_pass_score_percent",
                table: "lessons",
                sql: "pass_score_percent BETWEEN 50 AND 100");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lessons_type",
                table: "lessons",
                sql: "lesson_type IN ('Theory', 'Practice', 'Quiz')");

            migrationBuilder.CreateIndex(
                name: "IX_quiz_attempts_lesson_id",
                table: "quiz_attempts",
                column: "lesson_id");

            migrationBuilder.CreateIndex(
                name: "IX_quiz_attempts_user_id_lesson_id_started_at",
                table: "quiz_attempts",
                columns: new[] { "user_id", "lesson_id", "started_at" });

            migrationBuilder.CreateIndex(
                name: "IX_quiz_options_question_id_order_index",
                table: "quiz_options",
                columns: new[] { "question_id", "order_index" });

            migrationBuilder.CreateIndex(
                name: "IX_quiz_questions_lesson_id_order_index",
                table: "quiz_questions",
                columns: new[] { "lesson_id", "order_index" });

            migrationBuilder.CreateIndex(
                name: "IX_quiz_questions_related_lesson_id",
                table: "quiz_questions",
                column: "related_lesson_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "quiz_attempts");

            migrationBuilder.DropTable(
                name: "quiz_options");

            migrationBuilder.DropTable(
                name: "quiz_questions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_lessons_pass_score_percent",
                table: "lessons");

            migrationBuilder.Sql("ALTER TABLE lessons DROP CONSTRAINT IF EXISTS ck_lessons_type;");

            migrationBuilder.DropColumn(
                name: "pass_score_percent",
                table: "lessons");

            migrationBuilder.DropColumn(
                name: "quiz_question_count",
                table: "lessons");

            migrationBuilder.AddCheckConstraint(
                name: "ck_lessons_type",
                table: "lessons",
                sql: "lesson_type IN ('Theory', 'Practice')");
        }
    }
}
