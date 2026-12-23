using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CodeLearn.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddCommunityChatMemberAppearanceAndReadState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "chat_badge",
                table: "community_chat_members",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_read_at",
                table: "community_chat_members",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "name_color",
                table: "community_chat_members",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "chat_badge",
                table: "community_chat_members");

            migrationBuilder.DropColumn(
                name: "last_read_at",
                table: "community_chat_members");

            migrationBuilder.DropColumn(
                name: "name_color",
                table: "community_chat_members");
        }
    }
}
