using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EksarElmalal.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CustomQuestions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AddedQuestionIds",
                table: "Sessions",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<byte>(
                name: "QuestionMix",
                table: "Sessions",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)1);

            migrationBuilder.AddColumn<long>(
                name: "QuestionOwnerVisitorId",
                table: "Sessions",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sessions_QuestionOwnerVisitorId",
                table: "Sessions",
                column: "QuestionOwnerVisitorId");

            migrationBuilder.AddForeignKey(
                name: "FK_Sessions_Visitors_QuestionOwnerVisitorId",
                table: "Sessions",
                column: "QuestionOwnerVisitorId",
                principalTable: "Visitors",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Sessions_Visitors_QuestionOwnerVisitorId",
                table: "Sessions");

            migrationBuilder.DropIndex(
                name: "IX_Sessions_QuestionOwnerVisitorId",
                table: "Sessions");

            migrationBuilder.DropColumn(
                name: "AddedQuestionIds",
                table: "Sessions");

            migrationBuilder.DropColumn(
                name: "QuestionMix",
                table: "Sessions");

            migrationBuilder.DropColumn(
                name: "QuestionOwnerVisitorId",
                table: "Sessions");
        }
    }
}
