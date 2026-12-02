using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Contracting.Infrustructure.Migrations
{
    /// <inheritdoc />
    public partial class AddLineReviewAndTransferAssignee : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AssignedToId",
                schema: "business",
                table: "TransferRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AdjustedAt",
                schema: "business",
                table: "TransferRequestItems",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AdjustedById",
                schema: "business",
                table: "TransferRequestItems",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ApprovedQuantity",
                schema: "business",
                table: "TransferRequestItems",
                type: "decimal(18,4)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExclusionReason",
                schema: "business",
                table: "TransferRequestItems",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsExcluded",
                schema: "business",
                table: "TransferRequestItems",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AdjustedAt",
                schema: "business",
                table: "LaborAttendanceRecords",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AdjustedById",
                schema: "business",
                table: "LaborAttendanceRecords",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ApprovedAmount",
                schema: "business",
                table: "LaborAttendanceRecords",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExclusionReason",
                schema: "business",
                table: "LaborAttendanceRecords",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsExcluded",
                schema: "business",
                table: "LaborAttendanceRecords",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AdjustedAt",
                schema: "business",
                table: "FinancialClearanceItems",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AdjustedById",
                schema: "business",
                table: "FinancialClearanceItems",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ApprovedValue",
                schema: "business",
                table: "FinancialClearanceItems",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExclusionReason",
                schema: "business",
                table: "FinancialClearanceItems",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsExcluded",
                schema: "business",
                table: "FinancialClearanceItems",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_TransferRequests_AssignedToId",
                schema: "business",
                table: "TransferRequests",
                column: "AssignedToId");

            migrationBuilder.CreateIndex(
                name: "IX_TransferRequestItems_AdjustedById",
                schema: "business",
                table: "TransferRequestItems",
                column: "AdjustedById");

            migrationBuilder.CreateIndex(
                name: "IX_LaborAttendanceRecords_AdjustedById",
                schema: "business",
                table: "LaborAttendanceRecords",
                column: "AdjustedById");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialClearanceItems_AdjustedById",
                schema: "business",
                table: "FinancialClearanceItems",
                column: "AdjustedById");

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialClearanceItems_Engineers_AdjustedById",
                schema: "business",
                table: "FinancialClearanceItems",
                column: "AdjustedById",
                principalSchema: "master",
                principalTable: "Engineers",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_LaborAttendanceRecords_Engineers_AdjustedById",
                schema: "business",
                table: "LaborAttendanceRecords",
                column: "AdjustedById",
                principalSchema: "master",
                principalTable: "Engineers",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequestItems_Engineers_AdjustedById",
                schema: "business",
                table: "TransferRequestItems",
                column: "AdjustedById",
                principalSchema: "master",
                principalTable: "Engineers",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequests_Engineers_AssignedToId",
                schema: "business",
                table: "TransferRequests",
                column: "AssignedToId",
                principalSchema: "master",
                principalTable: "Engineers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_FinancialClearanceItems_Engineers_AdjustedById",
                schema: "business",
                table: "FinancialClearanceItems");

            migrationBuilder.DropForeignKey(
                name: "FK_LaborAttendanceRecords_Engineers_AdjustedById",
                schema: "business",
                table: "LaborAttendanceRecords");

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequestItems_Engineers_AdjustedById",
                schema: "business",
                table: "TransferRequestItems");

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequests_Engineers_AssignedToId",
                schema: "business",
                table: "TransferRequests");

            migrationBuilder.DropIndex(
                name: "IX_TransferRequests_AssignedToId",
                schema: "business",
                table: "TransferRequests");

            migrationBuilder.DropIndex(
                name: "IX_TransferRequestItems_AdjustedById",
                schema: "business",
                table: "TransferRequestItems");

            migrationBuilder.DropIndex(
                name: "IX_LaborAttendanceRecords_AdjustedById",
                schema: "business",
                table: "LaborAttendanceRecords");

            migrationBuilder.DropIndex(
                name: "IX_FinancialClearanceItems_AdjustedById",
                schema: "business",
                table: "FinancialClearanceItems");

            migrationBuilder.DropColumn(
                name: "AssignedToId",
                schema: "business",
                table: "TransferRequests");

            migrationBuilder.DropColumn(
                name: "AdjustedAt",
                schema: "business",
                table: "TransferRequestItems");

            migrationBuilder.DropColumn(
                name: "AdjustedById",
                schema: "business",
                table: "TransferRequestItems");

            migrationBuilder.DropColumn(
                name: "ApprovedQuantity",
                schema: "business",
                table: "TransferRequestItems");

            migrationBuilder.DropColumn(
                name: "ExclusionReason",
                schema: "business",
                table: "TransferRequestItems");

            migrationBuilder.DropColumn(
                name: "IsExcluded",
                schema: "business",
                table: "TransferRequestItems");

            migrationBuilder.DropColumn(
                name: "AdjustedAt",
                schema: "business",
                table: "LaborAttendanceRecords");

            migrationBuilder.DropColumn(
                name: "AdjustedById",
                schema: "business",
                table: "LaborAttendanceRecords");

            migrationBuilder.DropColumn(
                name: "ApprovedAmount",
                schema: "business",
                table: "LaborAttendanceRecords");

            migrationBuilder.DropColumn(
                name: "ExclusionReason",
                schema: "business",
                table: "LaborAttendanceRecords");

            migrationBuilder.DropColumn(
                name: "IsExcluded",
                schema: "business",
                table: "LaborAttendanceRecords");

            migrationBuilder.DropColumn(
                name: "AdjustedAt",
                schema: "business",
                table: "FinancialClearanceItems");

            migrationBuilder.DropColumn(
                name: "AdjustedById",
                schema: "business",
                table: "FinancialClearanceItems");

            migrationBuilder.DropColumn(
                name: "ApprovedValue",
                schema: "business",
                table: "FinancialClearanceItems");

            migrationBuilder.DropColumn(
                name: "ExclusionReason",
                schema: "business",
                table: "FinancialClearanceItems");

            migrationBuilder.DropColumn(
                name: "IsExcluded",
                schema: "business",
                table: "FinancialClearanceItems");
        }
    }
}
