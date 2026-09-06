using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST301_BoxClockAuthority : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CloudReceivedAt",
                table: "Sync_CommandInboxes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE [Sync_CommandInboxes] SET [CloudReceivedAt] = [FirstAttemptAt] WHERE [CloudReceivedAt] IS NULL");

            migrationBuilder.AlterColumn<DateTime>(
                name: "CloudReceivedAt",
                table: "Sync_CommandInboxes",
                type: "datetime2",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "datetime2",
                oldNullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsClockSkewed",
                table: "Devices_HardwareTerminals",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<long>(
                name: "LastClockSkewMilliseconds",
                table: "Devices_HardwareTerminals",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastReportedTime",
                table: "Devices_HardwareTerminals",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ClockBackwardJumpCount",
                table: "Devices_BranchBoxes",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "ClockDriftMilliseconds",
                table: "Devices_BranchBoxes",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ClockLastBackwardJumpAt",
                table: "Devices_BranchBoxes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ClockLastSynchronizedAt",
                table: "Devices_BranchBoxes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ClockRoundTripMilliseconds",
                table: "Devices_BranchBoxes",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ClockStatus",
                table: "Devices_BranchBoxes",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "TerminalClockWarningCount",
                table: "Devices_BranchBoxes",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_Devices_HardwareTerminals_BoxId_IsClockSkewed",
                table: "Devices_HardwareTerminals",
                columns: new[] { "BranchBoxId", "IsClockSkewed" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Devices_HardwareTerminals_BoxId_IsClockSkewed",
                table: "Devices_HardwareTerminals");

            migrationBuilder.DropColumn(
                name: "CloudReceivedAt",
                table: "Sync_CommandInboxes");

            migrationBuilder.DropColumn(
                name: "IsClockSkewed",
                table: "Devices_HardwareTerminals");

            migrationBuilder.DropColumn(
                name: "LastClockSkewMilliseconds",
                table: "Devices_HardwareTerminals");

            migrationBuilder.DropColumn(
                name: "LastReportedTime",
                table: "Devices_HardwareTerminals");

            migrationBuilder.DropColumn(
                name: "ClockBackwardJumpCount",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "ClockDriftMilliseconds",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "ClockLastBackwardJumpAt",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "ClockLastSynchronizedAt",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "ClockRoundTripMilliseconds",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "ClockStatus",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "TerminalClockWarningCount",
                table: "Devices_BranchBoxes");
        }
    }
}
