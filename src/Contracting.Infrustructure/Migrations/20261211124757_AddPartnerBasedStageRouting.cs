using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Contracting.Infrustructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPartnerBasedStageRouting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RoutingMode",
                schema: "master",
                table: "RequestWorkflowStages",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Fixed");

            migrationBuilder.AddColumn<Guid>(
                name: "PartnerId",
                schema: "master",
                table: "Engineers",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Partners",
                schema: "master",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    nameEn = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    nameAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    CreatedDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ModifiedDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeletedDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DeletedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Partners", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Partners_Branches_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "master",
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RequestWorkflowStagePartnerRoutes",
                schema: "master",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestWorkflowStageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PartnerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ModifiedDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeletedDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DeletedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequestWorkflowStagePartnerRoutes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RequestWorkflowStagePartnerRoutes_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalSchema: "master",
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RequestWorkflowStagePartnerRoutes_Partners_PartnerId",
                        column: x => x.PartnerId,
                        principalSchema: "master",
                        principalTable: "Partners",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RequestWorkflowStagePartnerRoutes_RequestWorkflowStages_RequestWorkflowStageId",
                        column: x => x.RequestWorkflowStageId,
                        principalSchema: "master",
                        principalTable: "RequestWorkflowStages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Engineers_PartnerId",
                schema: "master",
                table: "Engineers",
                column: "PartnerId");

            migrationBuilder.CreateIndex(
                name: "IX_Partners_BranchId",
                schema: "master",
                table: "Partners",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_Partners_BranchId_Code",
                schema: "master",
                table: "Partners",
                columns: new[] { "BranchId", "Code" },
                unique: true,
                filter: "[Code] IS NOT NULL AND [IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Partners_IsDeleted",
                schema: "master",
                table: "Partners",
                column: "IsDeleted");

            migrationBuilder.CreateIndex(
                name: "IX_RequestWorkflowStagePartnerRoutes_DepartmentId",
                schema: "master",
                table: "RequestWorkflowStagePartnerRoutes",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_RequestWorkflowStagePartnerRoutes_IsDeleted",
                schema: "master",
                table: "RequestWorkflowStagePartnerRoutes",
                column: "IsDeleted");

            migrationBuilder.CreateIndex(
                name: "IX_RequestWorkflowStagePartnerRoutes_PartnerId",
                schema: "master",
                table: "RequestWorkflowStagePartnerRoutes",
                column: "PartnerId");

            migrationBuilder.CreateIndex(
                name: "IX_RequestWorkflowStagePartnerRoutes_RequestWorkflowStageId_PartnerId",
                schema: "master",
                table: "RequestWorkflowStagePartnerRoutes",
                columns: new[] { "RequestWorkflowStageId", "PartnerId" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.AddForeignKey(
                name: "FK_Engineers_Partners_PartnerId",
                schema: "master",
                table: "Engineers",
                column: "PartnerId",
                principalSchema: "master",
                principalTable: "Partners",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Engineers_Partners_PartnerId",
                schema: "master",
                table: "Engineers");

            migrationBuilder.DropTable(
                name: "RequestWorkflowStagePartnerRoutes",
                schema: "master");

            migrationBuilder.DropTable(
                name: "Partners",
                schema: "master");

            migrationBuilder.DropIndex(
                name: "IX_Engineers_PartnerId",
                schema: "master",
                table: "Engineers");

            migrationBuilder.DropColumn(
                name: "RoutingMode",
                schema: "master",
                table: "RequestWorkflowStages");

            migrationBuilder.DropColumn(
                name: "PartnerId",
                schema: "master",
                table: "Engineers");
        }
    }
}
