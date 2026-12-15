using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Contracting.Infrustructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBilingualNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Language",
                schema: "security",
                table: "UserDeviceTokens",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BodyAr",
                schema: "helper",
                table: "NotificationLogs",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TitleAr",
                schema: "helper",
                table: "NotificationLogs",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Language",
                schema: "security",
                table: "UserDeviceTokens");

            migrationBuilder.DropColumn(
                name: "BodyAr",
                schema: "helper",
                table: "NotificationLogs");

            migrationBuilder.DropColumn(
                name: "TitleAr",
                schema: "helper",
                table: "NotificationLogs");
        }
    }
}
