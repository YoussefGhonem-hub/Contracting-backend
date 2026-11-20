using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Contracting.Infrustructure.Migrations
{
    /// <inheritdoc />
    public partial class AddConfigurableRequestWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CurrentStageId",
                schema: "business",
                table: "TransferRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DepartmentId",
                schema: "business",
                table: "TransferRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OriginDepartmentId",
                schema: "business",
                table: "TransferRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "WorkflowId",
                schema: "business",
                table: "TransferRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FromStageId",
                schema: "business",
                table: "TransferRequestActivities",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ToStageId",
                schema: "business",
                table: "TransferRequestActivities",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CurrentStageId",
                schema: "business",
                table: "LaborAttendanceRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OriginDepartmentId",
                schema: "business",
                table: "LaborAttendanceRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "WorkflowId",
                schema: "business",
                table: "LaborAttendanceRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FromStageId",
                schema: "business",
                table: "LaborAttendanceActivities",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ToStageId",
                schema: "business",
                table: "LaborAttendanceActivities",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CurrentStageId",
                schema: "business",
                table: "FinancialClearances",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OriginDepartmentId",
                schema: "business",
                table: "FinancialClearances",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "WorkflowId",
                schema: "business",
                table: "FinancialClearances",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FromStageId",
                schema: "business",
                table: "FinancialClearanceActivities",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ToStageId",
                schema: "business",
                table: "FinancialClearanceActivities",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AdjustedAt",
                schema: "business",
                table: "EngineerRequestSpecialFieldListItems",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AdjustedById",
                schema: "business",
                table: "EngineerRequestSpecialFieldListItems",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ApprovedQuantity",
                schema: "business",
                table: "EngineerRequestSpecialFieldListItems",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExclusionReason",
                schema: "business",
                table: "EngineerRequestSpecialFieldListItems",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsExcluded",
                schema: "business",
                table: "EngineerRequestSpecialFieldListItems",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AdjustedAt",
                table: "EngineerRequestSpecialFieldItems",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AdjustedById",
                table: "EngineerRequestSpecialFieldItems",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ApprovedQuantity",
                table: "EngineerRequestSpecialFieldItems",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExclusionReason",
                table: "EngineerRequestSpecialFieldItems",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsExcluded",
                table: "EngineerRequestSpecialFieldItems",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "CurrentStageId",
                schema: "business",
                table: "EngineerRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OriginDepartmentId",
                schema: "business",
                table: "EngineerRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "WorkflowId",
                schema: "business",
                table: "EngineerRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FromStageId",
                schema: "business",
                table: "EngineerRequestActivites",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FromStatusId",
                schema: "business",
                table: "EngineerRequestActivites",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ToStageId",
                schema: "business",
                table: "EngineerRequestActivites",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RequestWorkflows",
                schema: "master",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false, defaultValue: 1),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    NameEn = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    NameAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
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
                    table.PrimaryKey("PK_RequestWorkflows", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RequestWorkflows_Branches_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "master",
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RequestWorkflowStages",
                schema: "master",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestWorkflowId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StatusId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NameEn = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    NameAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CanAdjustItems = table.Column<bool>(type: "bit", nullable: false),
                    IsFinal = table.Column<bool>(type: "bit", nullable: false),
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
                    table.PrimaryKey("PK_RequestWorkflowStages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RequestWorkflowStages_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalSchema: "master",
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RequestWorkflowStages_RequestWorkflows_RequestWorkflowId",
                        column: x => x.RequestWorkflowId,
                        principalSchema: "master",
                        principalTable: "RequestWorkflows",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RequestWorkflowStages_Statuses_StatusId",
                        column: x => x.StatusId,
                        principalSchema: "master",
                        principalTable: "Statuses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TransferRequests_CurrentStageId",
                schema: "business",
                table: "TransferRequests",
                column: "CurrentStageId");

            migrationBuilder.CreateIndex(
                name: "IX_TransferRequests_DepartmentId",
                schema: "business",
                table: "TransferRequests",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_TransferRequests_OriginDepartmentId",
                schema: "business",
                table: "TransferRequests",
                column: "OriginDepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_TransferRequests_WorkflowId",
                schema: "business",
                table: "TransferRequests",
                column: "WorkflowId");

            migrationBuilder.CreateIndex(
                name: "IX_TransferRequestActivities_FromStageId",
                schema: "business",
                table: "TransferRequestActivities",
                column: "FromStageId");

            migrationBuilder.CreateIndex(
                name: "IX_TransferRequestActivities_ToStageId",
                schema: "business",
                table: "TransferRequestActivities",
                column: "ToStageId");

            migrationBuilder.CreateIndex(
                name: "IX_LaborAttendanceRequests_CurrentStageId",
                schema: "business",
                table: "LaborAttendanceRequests",
                column: "CurrentStageId");

            migrationBuilder.CreateIndex(
                name: "IX_LaborAttendanceRequests_OriginDepartmentId",
                schema: "business",
                table: "LaborAttendanceRequests",
                column: "OriginDepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_LaborAttendanceRequests_WorkflowId",
                schema: "business",
                table: "LaborAttendanceRequests",
                column: "WorkflowId");

            migrationBuilder.CreateIndex(
                name: "IX_LaborAttendanceActivities_FromStageId",
                schema: "business",
                table: "LaborAttendanceActivities",
                column: "FromStageId");

            migrationBuilder.CreateIndex(
                name: "IX_LaborAttendanceActivities_ToStageId",
                schema: "business",
                table: "LaborAttendanceActivities",
                column: "ToStageId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialClearances_CurrentStageId",
                schema: "business",
                table: "FinancialClearances",
                column: "CurrentStageId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialClearances_OriginDepartmentId",
                schema: "business",
                table: "FinancialClearances",
                column: "OriginDepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialClearances_WorkflowId",
                schema: "business",
                table: "FinancialClearances",
                column: "WorkflowId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialClearanceActivities_FromStageId",
                schema: "business",
                table: "FinancialClearanceActivities",
                column: "FromStageId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialClearanceActivities_ToStageId",
                schema: "business",
                table: "FinancialClearanceActivities",
                column: "ToStageId");

            migrationBuilder.CreateIndex(
                name: "IX_EngineerRequestSpecialFieldListItems_AdjustedById",
                schema: "business",
                table: "EngineerRequestSpecialFieldListItems",
                column: "AdjustedById");

            migrationBuilder.CreateIndex(
                name: "IX_EngineerRequestSpecialFieldItems_AdjustedById",
                table: "EngineerRequestSpecialFieldItems",
                column: "AdjustedById");

            migrationBuilder.CreateIndex(
                name: "IX_EngineerRequests_CurrentStageId",
                schema: "business",
                table: "EngineerRequests",
                column: "CurrentStageId");

            migrationBuilder.CreateIndex(
                name: "IX_EngineerRequests_OriginDepartmentId",
                schema: "business",
                table: "EngineerRequests",
                column: "OriginDepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_EngineerRequests_WorkflowId",
                schema: "business",
                table: "EngineerRequests",
                column: "WorkflowId");

            migrationBuilder.CreateIndex(
                name: "IX_EngineerRequestActivites_FromStageId",
                schema: "business",
                table: "EngineerRequestActivites",
                column: "FromStageId");

            migrationBuilder.CreateIndex(
                name: "IX_EngineerRequestActivites_FromStatusId",
                schema: "business",
                table: "EngineerRequestActivites",
                column: "FromStatusId");

            migrationBuilder.CreateIndex(
                name: "IX_EngineerRequestActivites_ToStageId",
                schema: "business",
                table: "EngineerRequestActivites",
                column: "ToStageId");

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

            migrationBuilder.CreateIndex(
                name: "IX_RequestWorkflows_IsDeleted",
                schema: "master",
                table: "RequestWorkflows",
                column: "IsDeleted");

            migrationBuilder.CreateIndex(
                name: "IX_RequestWorkflowStages_DepartmentId",
                schema: "master",
                table: "RequestWorkflowStages",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_RequestWorkflowStages_IsDeleted",
                schema: "master",
                table: "RequestWorkflowStages",
                column: "IsDeleted");

            migrationBuilder.CreateIndex(
                name: "IX_RequestWorkflowStages_RequestWorkflowId_Sequence",
                schema: "master",
                table: "RequestWorkflowStages",
                columns: new[] { "RequestWorkflowId", "Sequence" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_RequestWorkflowStages_StatusId",
                schema: "master",
                table: "RequestWorkflowStages",
                column: "StatusId");

            migrationBuilder.AddForeignKey(
                name: "FK_EngineerRequestActivites_RequestWorkflowStages_FromStageId",
                schema: "business",
                table: "EngineerRequestActivites",
                column: "FromStageId",
                principalSchema: "master",
                principalTable: "RequestWorkflowStages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EngineerRequestActivites_RequestWorkflowStages_ToStageId",
                schema: "business",
                table: "EngineerRequestActivites",
                column: "ToStageId",
                principalSchema: "master",
                principalTable: "RequestWorkflowStages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EngineerRequestActivites_Statuses_FromStatusId",
                schema: "business",
                table: "EngineerRequestActivites",
                column: "FromStatusId",
                principalSchema: "master",
                principalTable: "Statuses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EngineerRequests_Departments_OriginDepartmentId",
                schema: "business",
                table: "EngineerRequests",
                column: "OriginDepartmentId",
                principalSchema: "master",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EngineerRequests_RequestWorkflowStages_CurrentStageId",
                schema: "business",
                table: "EngineerRequests",
                column: "CurrentStageId",
                principalSchema: "master",
                principalTable: "RequestWorkflowStages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EngineerRequests_RequestWorkflows_WorkflowId",
                schema: "business",
                table: "EngineerRequests",
                column: "WorkflowId",
                principalSchema: "master",
                principalTable: "RequestWorkflows",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EngineerRequestSpecialFieldItems_Engineers_AdjustedById",
                table: "EngineerRequestSpecialFieldItems",
                column: "AdjustedById",
                principalSchema: "master",
                principalTable: "Engineers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_EngineerRequestSpecialFieldListItems_Engineers_AdjustedById",
                schema: "business",
                table: "EngineerRequestSpecialFieldListItems",
                column: "AdjustedById",
                principalSchema: "master",
                principalTable: "Engineers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialClearanceActivities_RequestWorkflowStages_FromStageId",
                schema: "business",
                table: "FinancialClearanceActivities",
                column: "FromStageId",
                principalSchema: "master",
                principalTable: "RequestWorkflowStages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialClearanceActivities_RequestWorkflowStages_ToStageId",
                schema: "business",
                table: "FinancialClearanceActivities",
                column: "ToStageId",
                principalSchema: "master",
                principalTable: "RequestWorkflowStages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialClearances_Departments_OriginDepartmentId",
                schema: "business",
                table: "FinancialClearances",
                column: "OriginDepartmentId",
                principalSchema: "master",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialClearances_RequestWorkflowStages_CurrentStageId",
                schema: "business",
                table: "FinancialClearances",
                column: "CurrentStageId",
                principalSchema: "master",
                principalTable: "RequestWorkflowStages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialClearances_RequestWorkflows_WorkflowId",
                schema: "business",
                table: "FinancialClearances",
                column: "WorkflowId",
                principalSchema: "master",
                principalTable: "RequestWorkflows",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LaborAttendanceActivities_RequestWorkflowStages_FromStageId",
                schema: "business",
                table: "LaborAttendanceActivities",
                column: "FromStageId",
                principalSchema: "master",
                principalTable: "RequestWorkflowStages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LaborAttendanceActivities_RequestWorkflowStages_ToStageId",
                schema: "business",
                table: "LaborAttendanceActivities",
                column: "ToStageId",
                principalSchema: "master",
                principalTable: "RequestWorkflowStages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LaborAttendanceRequests_Departments_OriginDepartmentId",
                schema: "business",
                table: "LaborAttendanceRequests",
                column: "OriginDepartmentId",
                principalSchema: "master",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LaborAttendanceRequests_RequestWorkflowStages_CurrentStageId",
                schema: "business",
                table: "LaborAttendanceRequests",
                column: "CurrentStageId",
                principalSchema: "master",
                principalTable: "RequestWorkflowStages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LaborAttendanceRequests_RequestWorkflows_WorkflowId",
                schema: "business",
                table: "LaborAttendanceRequests",
                column: "WorkflowId",
                principalSchema: "master",
                principalTable: "RequestWorkflows",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequestActivities_RequestWorkflowStages_FromStageId",
                schema: "business",
                table: "TransferRequestActivities",
                column: "FromStageId",
                principalSchema: "master",
                principalTable: "RequestWorkflowStages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequestActivities_RequestWorkflowStages_ToStageId",
                schema: "business",
                table: "TransferRequestActivities",
                column: "ToStageId",
                principalSchema: "master",
                principalTable: "RequestWorkflowStages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequests_Departments_DepartmentId",
                schema: "business",
                table: "TransferRequests",
                column: "DepartmentId",
                principalSchema: "master",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequests_Departments_OriginDepartmentId",
                schema: "business",
                table: "TransferRequests",
                column: "OriginDepartmentId",
                principalSchema: "master",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequests_RequestWorkflowStages_CurrentStageId",
                schema: "business",
                table: "TransferRequests",
                column: "CurrentStageId",
                principalSchema: "master",
                principalTable: "RequestWorkflowStages",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequests_RequestWorkflows_WorkflowId",
                schema: "business",
                table: "TransferRequests",
                column: "WorkflowId",
                principalSchema: "master",
                principalTable: "RequestWorkflows",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // ── Backfill: TransferRequests.DepartmentId ──────────────────────────────────
            // Transfer requests never had a department of their own — every query that needed
            // one derived it from RequestedBy.Department. Copying that same value in means the
            // new column starts out agreeing with what the old queries already returned, so
            // existing transfers keep behaving identically. Only a stage workflow writes to it
            // afterwards.
            migrationBuilder.Sql(@"
UPDATE tr
SET DepartmentId = e.DepartmentId
FROM business.TransferRequests tr
JOIN master.Engineers e ON e.Id = tr.RequestedById
WHERE tr.DepartmentId IS NULL
  AND e.DepartmentId IS NOT NULL;
");

            // ── Backfill: OriginDepartmentId ─────────────────────────────────────────────
            // DepartmentId now means "the department that owns the request right now" and moves
            // as stages advance. For every request that predates the workflow it has never
            // moved, so where it is IS where it was submitted.
            migrationBuilder.Sql(@"
UPDATE business.EngineerRequests
SET OriginDepartmentId = DepartmentId
WHERE OriginDepartmentId IS NULL AND DepartmentId IS NOT NULL;

UPDATE business.FinancialClearances
SET OriginDepartmentId = DepartmentId
WHERE OriginDepartmentId IS NULL AND DepartmentId IS NOT NULL;

UPDATE business.LaborAttendanceRequests
SET OriginDepartmentId = DepartmentId
WHERE OriginDepartmentId IS NULL AND DepartmentId IS NOT NULL;

UPDATE business.TransferRequests
SET OriginDepartmentId = DepartmentId
WHERE OriginDepartmentId IS NULL AND DepartmentId IS NOT NULL;
");

            // ── Backfill: EngineerRequestActivites.FromStatusId ──────────────────────────
            // This table only ever stored the resulting status, unlike the other three activity
            // tables which store From and To. Rows written before this column existed have no
            // "from" to recover, so they stay null rather than being guessed at — the stage
            // history simply starts from the first row written after this migration.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_EngineerRequestActivites_RequestWorkflowStages_FromStageId",
                schema: "business",
                table: "EngineerRequestActivites");

            migrationBuilder.DropForeignKey(
                name: "FK_EngineerRequestActivites_RequestWorkflowStages_ToStageId",
                schema: "business",
                table: "EngineerRequestActivites");

            migrationBuilder.DropForeignKey(
                name: "FK_EngineerRequestActivites_Statuses_FromStatusId",
                schema: "business",
                table: "EngineerRequestActivites");

            migrationBuilder.DropForeignKey(
                name: "FK_EngineerRequests_Departments_OriginDepartmentId",
                schema: "business",
                table: "EngineerRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_EngineerRequests_RequestWorkflowStages_CurrentStageId",
                schema: "business",
                table: "EngineerRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_EngineerRequests_RequestWorkflows_WorkflowId",
                schema: "business",
                table: "EngineerRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_EngineerRequestSpecialFieldItems_Engineers_AdjustedById",
                table: "EngineerRequestSpecialFieldItems");

            migrationBuilder.DropForeignKey(
                name: "FK_EngineerRequestSpecialFieldListItems_Engineers_AdjustedById",
                schema: "business",
                table: "EngineerRequestSpecialFieldListItems");

            migrationBuilder.DropForeignKey(
                name: "FK_FinancialClearanceActivities_RequestWorkflowStages_FromStageId",
                schema: "business",
                table: "FinancialClearanceActivities");

            migrationBuilder.DropForeignKey(
                name: "FK_FinancialClearanceActivities_RequestWorkflowStages_ToStageId",
                schema: "business",
                table: "FinancialClearanceActivities");

            migrationBuilder.DropForeignKey(
                name: "FK_FinancialClearances_Departments_OriginDepartmentId",
                schema: "business",
                table: "FinancialClearances");

            migrationBuilder.DropForeignKey(
                name: "FK_FinancialClearances_RequestWorkflowStages_CurrentStageId",
                schema: "business",
                table: "FinancialClearances");

            migrationBuilder.DropForeignKey(
                name: "FK_FinancialClearances_RequestWorkflows_WorkflowId",
                schema: "business",
                table: "FinancialClearances");

            migrationBuilder.DropForeignKey(
                name: "FK_LaborAttendanceActivities_RequestWorkflowStages_FromStageId",
                schema: "business",
                table: "LaborAttendanceActivities");

            migrationBuilder.DropForeignKey(
                name: "FK_LaborAttendanceActivities_RequestWorkflowStages_ToStageId",
                schema: "business",
                table: "LaborAttendanceActivities");

            migrationBuilder.DropForeignKey(
                name: "FK_LaborAttendanceRequests_Departments_OriginDepartmentId",
                schema: "business",
                table: "LaborAttendanceRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_LaborAttendanceRequests_RequestWorkflowStages_CurrentStageId",
                schema: "business",
                table: "LaborAttendanceRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_LaborAttendanceRequests_RequestWorkflows_WorkflowId",
                schema: "business",
                table: "LaborAttendanceRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequestActivities_RequestWorkflowStages_FromStageId",
                schema: "business",
                table: "TransferRequestActivities");

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequestActivities_RequestWorkflowStages_ToStageId",
                schema: "business",
                table: "TransferRequestActivities");

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequests_Departments_DepartmentId",
                schema: "business",
                table: "TransferRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequests_Departments_OriginDepartmentId",
                schema: "business",
                table: "TransferRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequests_RequestWorkflowStages_CurrentStageId",
                schema: "business",
                table: "TransferRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequests_RequestWorkflows_WorkflowId",
                schema: "business",
                table: "TransferRequests");

            migrationBuilder.DropTable(
                name: "RequestWorkflowStages",
                schema: "master");

            migrationBuilder.DropTable(
                name: "RequestWorkflows",
                schema: "master");

            migrationBuilder.DropIndex(
                name: "IX_TransferRequests_CurrentStageId",
                schema: "business",
                table: "TransferRequests");

            migrationBuilder.DropIndex(
                name: "IX_TransferRequests_DepartmentId",
                schema: "business",
                table: "TransferRequests");

            migrationBuilder.DropIndex(
                name: "IX_TransferRequests_OriginDepartmentId",
                schema: "business",
                table: "TransferRequests");

            migrationBuilder.DropIndex(
                name: "IX_TransferRequests_WorkflowId",
                schema: "business",
                table: "TransferRequests");

            migrationBuilder.DropIndex(
                name: "IX_TransferRequestActivities_FromStageId",
                schema: "business",
                table: "TransferRequestActivities");

            migrationBuilder.DropIndex(
                name: "IX_TransferRequestActivities_ToStageId",
                schema: "business",
                table: "TransferRequestActivities");

            migrationBuilder.DropIndex(
                name: "IX_LaborAttendanceRequests_CurrentStageId",
                schema: "business",
                table: "LaborAttendanceRequests");

            migrationBuilder.DropIndex(
                name: "IX_LaborAttendanceRequests_OriginDepartmentId",
                schema: "business",
                table: "LaborAttendanceRequests");

            migrationBuilder.DropIndex(
                name: "IX_LaborAttendanceRequests_WorkflowId",
                schema: "business",
                table: "LaborAttendanceRequests");

            migrationBuilder.DropIndex(
                name: "IX_LaborAttendanceActivities_FromStageId",
                schema: "business",
                table: "LaborAttendanceActivities");

            migrationBuilder.DropIndex(
                name: "IX_LaborAttendanceActivities_ToStageId",
                schema: "business",
                table: "LaborAttendanceActivities");

            migrationBuilder.DropIndex(
                name: "IX_FinancialClearances_CurrentStageId",
                schema: "business",
                table: "FinancialClearances");

            migrationBuilder.DropIndex(
                name: "IX_FinancialClearances_OriginDepartmentId",
                schema: "business",
                table: "FinancialClearances");

            migrationBuilder.DropIndex(
                name: "IX_FinancialClearances_WorkflowId",
                schema: "business",
                table: "FinancialClearances");

            migrationBuilder.DropIndex(
                name: "IX_FinancialClearanceActivities_FromStageId",
                schema: "business",
                table: "FinancialClearanceActivities");

            migrationBuilder.DropIndex(
                name: "IX_FinancialClearanceActivities_ToStageId",
                schema: "business",
                table: "FinancialClearanceActivities");

            migrationBuilder.DropIndex(
                name: "IX_EngineerRequestSpecialFieldListItems_AdjustedById",
                schema: "business",
                table: "EngineerRequestSpecialFieldListItems");

            migrationBuilder.DropIndex(
                name: "IX_EngineerRequestSpecialFieldItems_AdjustedById",
                table: "EngineerRequestSpecialFieldItems");

            migrationBuilder.DropIndex(
                name: "IX_EngineerRequests_CurrentStageId",
                schema: "business",
                table: "EngineerRequests");

            migrationBuilder.DropIndex(
                name: "IX_EngineerRequests_OriginDepartmentId",
                schema: "business",
                table: "EngineerRequests");

            migrationBuilder.DropIndex(
                name: "IX_EngineerRequests_WorkflowId",
                schema: "business",
                table: "EngineerRequests");

            migrationBuilder.DropIndex(
                name: "IX_EngineerRequestActivites_FromStageId",
                schema: "business",
                table: "EngineerRequestActivites");

            migrationBuilder.DropIndex(
                name: "IX_EngineerRequestActivites_FromStatusId",
                schema: "business",
                table: "EngineerRequestActivites");

            migrationBuilder.DropIndex(
                name: "IX_EngineerRequestActivites_ToStageId",
                schema: "business",
                table: "EngineerRequestActivites");

            migrationBuilder.DropColumn(
                name: "CurrentStageId",
                schema: "business",
                table: "TransferRequests");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                schema: "business",
                table: "TransferRequests");

            migrationBuilder.DropColumn(
                name: "OriginDepartmentId",
                schema: "business",
                table: "TransferRequests");

            migrationBuilder.DropColumn(
                name: "WorkflowId",
                schema: "business",
                table: "TransferRequests");

            migrationBuilder.DropColumn(
                name: "FromStageId",
                schema: "business",
                table: "TransferRequestActivities");

            migrationBuilder.DropColumn(
                name: "ToStageId",
                schema: "business",
                table: "TransferRequestActivities");

            migrationBuilder.DropColumn(
                name: "CurrentStageId",
                schema: "business",
                table: "LaborAttendanceRequests");

            migrationBuilder.DropColumn(
                name: "OriginDepartmentId",
                schema: "business",
                table: "LaborAttendanceRequests");

            migrationBuilder.DropColumn(
                name: "WorkflowId",
                schema: "business",
                table: "LaborAttendanceRequests");

            migrationBuilder.DropColumn(
                name: "FromStageId",
                schema: "business",
                table: "LaborAttendanceActivities");

            migrationBuilder.DropColumn(
                name: "ToStageId",
                schema: "business",
                table: "LaborAttendanceActivities");

            migrationBuilder.DropColumn(
                name: "CurrentStageId",
                schema: "business",
                table: "FinancialClearances");

            migrationBuilder.DropColumn(
                name: "OriginDepartmentId",
                schema: "business",
                table: "FinancialClearances");

            migrationBuilder.DropColumn(
                name: "WorkflowId",
                schema: "business",
                table: "FinancialClearances");

            migrationBuilder.DropColumn(
                name: "FromStageId",
                schema: "business",
                table: "FinancialClearanceActivities");

            migrationBuilder.DropColumn(
                name: "ToStageId",
                schema: "business",
                table: "FinancialClearanceActivities");

            migrationBuilder.DropColumn(
                name: "AdjustedAt",
                schema: "business",
                table: "EngineerRequestSpecialFieldListItems");

            migrationBuilder.DropColumn(
                name: "AdjustedById",
                schema: "business",
                table: "EngineerRequestSpecialFieldListItems");

            migrationBuilder.DropColumn(
                name: "ApprovedQuantity",
                schema: "business",
                table: "EngineerRequestSpecialFieldListItems");

            migrationBuilder.DropColumn(
                name: "ExclusionReason",
                schema: "business",
                table: "EngineerRequestSpecialFieldListItems");

            migrationBuilder.DropColumn(
                name: "IsExcluded",
                schema: "business",
                table: "EngineerRequestSpecialFieldListItems");

            migrationBuilder.DropColumn(
                name: "AdjustedAt",
                table: "EngineerRequestSpecialFieldItems");

            migrationBuilder.DropColumn(
                name: "AdjustedById",
                table: "EngineerRequestSpecialFieldItems");

            migrationBuilder.DropColumn(
                name: "ApprovedQuantity",
                table: "EngineerRequestSpecialFieldItems");

            migrationBuilder.DropColumn(
                name: "ExclusionReason",
                table: "EngineerRequestSpecialFieldItems");

            migrationBuilder.DropColumn(
                name: "IsExcluded",
                table: "EngineerRequestSpecialFieldItems");

            migrationBuilder.DropColumn(
                name: "CurrentStageId",
                schema: "business",
                table: "EngineerRequests");

            migrationBuilder.DropColumn(
                name: "OriginDepartmentId",
                schema: "business",
                table: "EngineerRequests");

            migrationBuilder.DropColumn(
                name: "WorkflowId",
                schema: "business",
                table: "EngineerRequests");

            migrationBuilder.DropColumn(
                name: "FromStageId",
                schema: "business",
                table: "EngineerRequestActivites");

            migrationBuilder.DropColumn(
                name: "FromStatusId",
                schema: "business",
                table: "EngineerRequestActivites");

            migrationBuilder.DropColumn(
                name: "ToStageId",
                schema: "business",
                table: "EngineerRequestActivites");
        }
    }
}
