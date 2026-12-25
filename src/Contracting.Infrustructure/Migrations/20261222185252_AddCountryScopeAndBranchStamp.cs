using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Contracting.Infrustructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCountryScopeAndBranchStamp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "HasAllBranches",
                schema: "security",
                table: "Users",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "BranchId",
                schema: "business",
                table: "TransferRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "BranchId",
                schema: "business",
                table: "LaborAttendanceRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "BranchId",
                schema: "business",
                table: "FinancialClearances",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "BranchId",
                schema: "business",
                table: "EngineerRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "UserBranchAccess",
                schema: "security",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserBranchAccess", x => new { x.UserId, x.BranchId });
                    table.ForeignKey(
                        name: "FK_UserBranchAccess_Branches_BranchId",
                        column: x => x.BranchId,
                        principalSchema: "master",
                        principalTable: "Branches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserBranchAccess_Users_UserId",
                        column: x => x.UserId,
                        principalSchema: "security",
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TransferRequests_BranchId",
                schema: "business",
                table: "TransferRequests",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_LaborAttendanceRequests_BranchId",
                schema: "business",
                table: "LaborAttendanceRequests",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialClearances_BranchId",
                schema: "business",
                table: "FinancialClearances",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_EngineerRequests_BranchId",
                schema: "business",
                table: "EngineerRequests",
                column: "BranchId");

            migrationBuilder.CreateIndex(
                name: "IX_UserBranchAccess_BranchId",
                schema: "security",
                table: "UserBranchAccess",
                column: "BranchId");

            migrationBuilder.AddForeignKey(
                name: "FK_EngineerRequests_Branches_BranchId",
                schema: "business",
                table: "EngineerRequests",
                column: "BranchId",
                principalSchema: "master",
                principalTable: "Branches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_FinancialClearances_Branches_BranchId",
                schema: "business",
                table: "FinancialClearances",
                column: "BranchId",
                principalSchema: "master",
                principalTable: "Branches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LaborAttendanceRequests_Branches_BranchId",
                schema: "business",
                table: "LaborAttendanceRequests",
                column: "BranchId",
                principalSchema: "master",
                principalTable: "Branches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequests_Branches_BranchId",
                schema: "business",
                table: "TransferRequests",
                column: "BranchId",
                principalSchema: "master",
                principalTable: "Branches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            BackfillBranches(migrationBuilder);
            KeepBackOfficeViewUnchanged(migrationBuilder);
            SeedProfilePermissions(migrationBuilder);
        }

        // ── Data ────────────────────────────────────────────────────────────────────────────────
        // Same source order the DbContext uses for new rows: department → project → requester's
        // department. Soft-deleted departments/projects/engineers are used too: they still say
        // which country the record came from. Rows matching none stay NULL (visible to
        // all-countries users only) — see the report query in COUNTRY_SCOPED_SUPER_ADMIN_DESIGN.md.

        private static void BackfillBranches(MigrationBuilder mb)
        {
            void Backfill(string table, string projectColumn, string requesterColumn)
            {
                mb.Sql($@"
UPDATE r SET r.BranchId = d.BranchId
FROM business.{table} r
JOIN master.Departments d ON d.Id = r.DepartmentId
WHERE r.BranchId IS NULL;

UPDATE r SET r.BranchId = p.BranchId
FROM business.{table} r
JOIN master.Projects p ON p.Id = r.{projectColumn}
WHERE r.BranchId IS NULL AND p.BranchId IS NOT NULL;

UPDATE r SET r.BranchId = d.BranchId
FROM business.{table} r
JOIN master.Engineers e ON e.Id = r.{requesterColumn}
JOIN master.Departments d ON d.Id = e.DepartmentId
WHERE r.BranchId IS NULL;");
            }

            Backfill("EngineerRequests",        "ProjectId",       "EngineerId");
            Backfill("LaborAttendanceRequests", "ProjectId",       "SupervisorId");
            Backfill("FinancialClearances",     "ProjectId",       "RequestedById");
            Backfill("TransferRequests",        "SourceProjectId", "RequestedById");

            // A transfer with no source project may still name its destination.
            mb.Sql(@"
UPDATE r SET r.BranchId = p.BranchId
FROM business.TransferRequests r
JOIN master.Projects p ON p.Id = r.DestinationProjectId
WHERE r.BranchId IS NULL AND p.BranchId IS NOT NULL;");
        }

        /// <summary>
        /// HasAllBranches defaults to false (fail closed). Every existing back-office account saw
        /// every country before this release and must keep doing so; country limits are applied
        /// only to accounts created or edited from now on.
        /// </summary>
        private static void KeepBackOfficeViewUnchanged(MigrationBuilder mb)
        {
            mb.Sql(@"
UPDATE u SET u.HasAllBranches = 1
FROM security.Users u
WHERE EXISTS (
    SELECT 1 FROM security.UserRoles ur
    JOIN security.Roles r ON r.Id = ur.RoleId
    WHERE ur.UserId = u.Id
      AND r.Name IN ('SuperAdmin', 'Admin', 'IT', 'Accounts', 'Viewer'));");
        }

        /// <summary>
        /// Gives the built-in back-office profiles the permissions that mirror what their role
        /// already allows today, so nothing changes when endpoints move from role checks to
        /// permission checks. SuperAdmin needs no rows: it holds every permission implicitly.
        /// Seeded once here, not on every startup, so the owner can remove a permission later
        /// without it coming back.
        /// </summary>
        private static void SeedProfilePermissions(MigrationBuilder mb)
        {
            void Grant(string role, params string[] permissions)
            {
                foreach (var permission in permissions)
                {
                    mb.Sql($@"
INSERT INTO security.RoleClaims (RoleId, ClaimType, ClaimValue)
SELECT r.Id, 'permission', '{permission}'
FROM security.Roles r
WHERE r.Name = '{role}'
  AND NOT EXISTS (SELECT 1 FROM security.RoleClaims rc
                  WHERE rc.RoleId = r.Id AND rc.ClaimType = 'permission' AND rc.ClaimValue = '{permission}');");
                }
            }

            // Admin today: sees every request and dashboard, manages clients and chats, resets
            // engineers' passwords. It does NOT have the SuperAdmin/IT setup endpoints.
            Grant("Admin",
                "Dashboard.View",
                "Requests.ViewAll", "Requests.Act", "Requests.Delete",
                "Reports.View", "Reports.Export",
                "Projects.View",
                "Engineers.View", "Engineers.Manage",
                "Departments.View",
                "Clients.View", "Clients.Manage",
                "Chat.Manage");

            // IT today: the SuperAdmin/IT setup endpoints and client management.
            Grant("IT",
                "Setup.Manage",
                "Projects.View", "Projects.Manage",
                "Departments.View", "Departments.Manage",
                "Partners.Manage",
                "Workflows.Manage",
                "Clients.View", "Clients.Manage");

            // Accounts today: client management only.
            Grant("Accounts",
                "Clients.View", "Clients.Manage");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM security.RoleClaims WHERE ClaimType = 'permission';");

            migrationBuilder.DropForeignKey(
                name: "FK_EngineerRequests_Branches_BranchId",
                schema: "business",
                table: "EngineerRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_FinancialClearances_Branches_BranchId",
                schema: "business",
                table: "FinancialClearances");

            migrationBuilder.DropForeignKey(
                name: "FK_LaborAttendanceRequests_Branches_BranchId",
                schema: "business",
                table: "LaborAttendanceRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequests_Branches_BranchId",
                schema: "business",
                table: "TransferRequests");

            migrationBuilder.DropTable(
                name: "UserBranchAccess",
                schema: "security");

            migrationBuilder.DropIndex(
                name: "IX_TransferRequests_BranchId",
                schema: "business",
                table: "TransferRequests");

            migrationBuilder.DropIndex(
                name: "IX_LaborAttendanceRequests_BranchId",
                schema: "business",
                table: "LaborAttendanceRequests");

            migrationBuilder.DropIndex(
                name: "IX_FinancialClearances_BranchId",
                schema: "business",
                table: "FinancialClearances");

            migrationBuilder.DropIndex(
                name: "IX_EngineerRequests_BranchId",
                schema: "business",
                table: "EngineerRequests");

            migrationBuilder.DropColumn(
                name: "HasAllBranches",
                schema: "security",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "BranchId",
                schema: "business",
                table: "TransferRequests");

            migrationBuilder.DropColumn(
                name: "BranchId",
                schema: "business",
                table: "LaborAttendanceRequests");

            migrationBuilder.DropColumn(
                name: "BranchId",
                schema: "business",
                table: "FinancialClearances");

            migrationBuilder.DropColumn(
                name: "BranchId",
                schema: "business",
                table: "EngineerRequests");
        }
    }
}
