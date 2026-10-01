using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST317_BranchBoxHeartbeatTelemetry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "CatalogAgeSeconds",
                table: "Devices_BranchBoxes",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CatalogConsecutiveFailureCount",
                table: "Devices_BranchBoxes",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "CatalogLastAttemptAt",
                table: "Devices_BranchBoxes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CatalogLastSuccessAt",
                table: "Devices_BranchBoxes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CatalogVersion",
                table: "Devices_BranchBoxes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsCatalogStale",
                table: "Devices_BranchBoxes",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CatalogAgeSeconds",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "CatalogConsecutiveFailureCount",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "CatalogLastAttemptAt",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "CatalogLastSuccessAt",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "CatalogVersion",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "IsCatalogStale",
                table: "Devices_BranchBoxes");
        }
    }
}
