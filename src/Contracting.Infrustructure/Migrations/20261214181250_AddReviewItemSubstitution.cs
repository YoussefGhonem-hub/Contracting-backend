using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Contracting.Infrustructure.Migrations
{
    /// <inheritdoc />
    public partial class AddReviewItemSubstitution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApprovedValue",
                schema: "business",
                table: "EngineerRequestSpecialFieldListItems",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SubstitutionReason",
                schema: "business",
                table: "EngineerRequestSpecialFieldListItems",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ApprovedConstructionItemId",
                table: "EngineerRequestSpecialFieldItems",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SubstitutionReason",
                table: "EngineerRequestSpecialFieldItems",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_EngineerRequestSpecialFieldItems_ApprovedConstructionItemId",
                table: "EngineerRequestSpecialFieldItems",
                column: "ApprovedConstructionItemId");

            migrationBuilder.AddForeignKey(
                name: "FK_EngineerRequestSpecialFieldItems_ConstructionItems_ApprovedConstructionItemId",
                table: "EngineerRequestSpecialFieldItems",
                column: "ApprovedConstructionItemId",
                principalSchema: "master",
                principalTable: "ConstructionItems",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_EngineerRequestSpecialFieldItems_ConstructionItems_ApprovedConstructionItemId",
                table: "EngineerRequestSpecialFieldItems");

            migrationBuilder.DropIndex(
                name: "IX_EngineerRequestSpecialFieldItems_ApprovedConstructionItemId",
                table: "EngineerRequestSpecialFieldItems");

            migrationBuilder.DropColumn(
                name: "ApprovedValue",
                schema: "business",
                table: "EngineerRequestSpecialFieldListItems");

            migrationBuilder.DropColumn(
                name: "SubstitutionReason",
                schema: "business",
                table: "EngineerRequestSpecialFieldListItems");

            migrationBuilder.DropColumn(
                name: "ApprovedConstructionItemId",
                table: "EngineerRequestSpecialFieldItems");

            migrationBuilder.DropColumn(
                name: "SubstitutionReason",
                table: "EngineerRequestSpecialFieldItems");
        }
    }
}
