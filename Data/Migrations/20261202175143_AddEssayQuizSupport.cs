using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AUBDigitalAcademy.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddEssayQuizSupport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "GradedAt",
                table: "QuizSubmissions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GradedById",
                table: "QuizSubmissions",
                type: "nvarchar(450)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsManualGradingCompleted",
                table: "QuizSubmissions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "RequiresManualGrading",
                table: "QuizSubmissions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Feedback",
                table: "QuizSubmissionAnswers",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AnswerText",
                table: "QuizAttemptAnswers",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_QuizSubmissions_GradedById",
                table: "QuizSubmissions",
                column: "GradedById");

            migrationBuilder.AddForeignKey(
                name: "FK_QuizSubmissions_AspNetUsers_GradedById",
                table: "QuizSubmissions",
                column: "GradedById",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_QuizSubmissions_AspNetUsers_GradedById",
                table: "QuizSubmissions");

            migrationBuilder.DropIndex(
                name: "IX_QuizSubmissions_GradedById",
                table: "QuizSubmissions");

            migrationBuilder.DropColumn(
                name: "GradedAt",
                table: "QuizSubmissions");

            migrationBuilder.DropColumn(
                name: "GradedById",
                table: "QuizSubmissions");

            migrationBuilder.DropColumn(
                name: "IsManualGradingCompleted",
                table: "QuizSubmissions");

            migrationBuilder.DropColumn(
                name: "RequiresManualGrading",
                table: "QuizSubmissions");

            migrationBuilder.DropColumn(
                name: "Feedback",
                table: "QuizSubmissionAnswers");

            migrationBuilder.DropColumn(
                name: "AnswerText",
                table: "QuizAttemptAnswers");
        }
    }
}
