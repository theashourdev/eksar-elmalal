using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EksarElmalal.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class GameEngine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "Players");

            migrationBuilder.AddColumn<byte>(
                name: "VoteSeconds",
                table: "Sessions",
                type: "tinyint",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "VotingEndsAt",
                table: "Rounds",
                type: "datetimeoffset(3)",
                precision: 3,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Nickname",
                table: "Players",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                collation: "Latin1_General_100_BIN2",
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20);

            migrationBuilder.AddColumn<byte>(
                name: "FirstRoundNo",
                table: "Players",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)1);

            migrationBuilder.AddColumn<byte>(
                name: "Status",
                table: "Players",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)1);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "VoteSeconds",
                table: "Sessions");

            migrationBuilder.DropColumn(
                name: "VotingEndsAt",
                table: "Rounds");

            migrationBuilder.DropColumn(
                name: "FirstRoundNo",
                table: "Players");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "Players");

            migrationBuilder.AlterColumn<string>(
                name: "Nickname",
                table: "Players",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20,
                oldCollation: "Latin1_General_100_BIN2");

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "Players",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }
    }
}
