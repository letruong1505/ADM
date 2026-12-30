using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AssetManager.Data.Migrations
{
    /// <inheritdoc />
    public partial class PhieuSuaChua : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Detail",
                table: "MaintenanceRecords",
                type: "nvarchar(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Number",
                table: "MaintenanceRecords",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReportedBy",
                table: "MaintenanceRecords",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_MaintenanceRecords_Number",
                table: "MaintenanceRecords",
                column: "Number");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_MaintenanceRecords_Number",
                table: "MaintenanceRecords");

            migrationBuilder.DropColumn(
                name: "Detail",
                table: "MaintenanceRecords");

            migrationBuilder.DropColumn(
                name: "Number",
                table: "MaintenanceRecords");

            migrationBuilder.DropColumn(
                name: "ReportedBy",
                table: "MaintenanceRecords");
        }
    }
}
