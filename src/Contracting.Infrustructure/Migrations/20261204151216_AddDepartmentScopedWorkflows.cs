using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Contracting.Infrustructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDepartmentScopedWorkflows : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RequestWorkflows_BranchId_RequestType",
                schema: "master",
                table: "RequestWorkflows");

            migrationBuilder.DropIndex(
                name: "IX_RequestWorkflows_BranchId_RequestType_Version",
                schema: "master",
                table: "RequestWorkflows");

            migrationBuilder.AddColumn<Guid>(
                name: "DepartmentId",
                schema: "master",
                table: "RequestWorkflows",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_RequestWorkflows_BranchId_RequestType_DepartmentId",
                schema: "master",
                table: "RequestWorkflows",
                columns: new[] { "BranchId", "RequestType", "DepartmentId" },
                unique: true,
                filter: "[IsActive] = 1 AND [IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_RequestWorkflows_BranchId_RequestType_DepartmentId_Version",
                schema: "master",
                table: "RequestWorkflows",
                columns: new[] { "BranchId", "RequestType", "DepartmentId", "Version" });

            migrationBuilder.CreateIndex(
                name: "IX_RequestWorkflows_DepartmentId",
                schema: "master",
                table: "RequestWorkflows",
                column: "DepartmentId");

            migrationBuilder.AddForeignKey(
                name: "FK_RequestWorkflows_Departments_DepartmentId",
                schema: "master",
                table: "RequestWorkflows",
                column: "DepartmentId",
                principalSchema: "master",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RequestWorkflows_Departments_DepartmentId",
                schema: "master",
                table: "RequestWorkflows");

            migrationBuilder.DropIndex(
                name: "IX_RequestWorkflows_BranchId_RequestType_DepartmentId",
                schema: "master",
                table: "RequestWorkflows");

            migrationBuilder.DropIndex(
                name: "IX_RequestWorkflows_BranchId_RequestType_DepartmentId_Version",
                schema: "master",
                table: "RequestWorkflows");

            migrationBuilder.DropIndex(
                name: "IX_RequestWorkflows_DepartmentId",
                schema: "master",
                table: "RequestWorkflows");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                schema: "master",
                table: "RequestWorkflows");

            migrationBuilder.CreateIndex(
                name: "IX_RequestWorkflows_BranchId_RequestType",
                schema: "master",
                table: "RequestWorkflows",
                columns: new[] { "BranchId", "RequestType" },
                unique: true,
                filter: "[IsActive] = 1 AND [IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_RequestWorkflows_BranchId_RequestType_Version",
                schema: "master",
                table: "RequestWorkflows",
                columns: new[] { "BranchId", "RequestType", "Version" });
        }
    }
}
