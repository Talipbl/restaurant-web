using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <summary>
    /// bkz. REST-320 - kutunun heartbeat ile bildirdiği başlangıç aktarımı ilerlemesi.
    ///
    /// <para>
    /// İki tablo: <c>Sync_BootstrapRuns.FinalWatermark</c> kutunun koşusuna paketin kapsadığı
    /// son anı yazar (manifest diskteki chunk'larla birlikte silinebiliyor);
    /// <c>Devices_BranchBoxes.BootstrapRun*</c> kolonları bulutun gördüğü son ilerlemedir.
    /// Hepsi nullable veya sıfır varsayılanlı: mevcut satırlar ve REST-320 öncesi sürüm çalıştıran
    /// kutular bu alanları hiç göndermez.
    /// </para>
    /// </summary>
    public partial class REST320_BranchBox_Bootstrap_Telemetry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FinalWatermark",
                table: "Sync_BootstrapRuns",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "BootstrapRunAppliedRecordCount",
                table: "Devices_BranchBoxes",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "BootstrapRunAppliedSectionCount",
                table: "Devices_BranchBoxes",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "BootstrapRunCurrentSectionName",
                table: "Devices_BranchBoxes",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BootstrapRunFailureCode",
                table: "Devices_BranchBoxes",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BootstrapRunLastAppliedAt",
                table: "Devices_BranchBoxes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "BootstrapRunPackageId",
                table: "Devices_BranchBoxes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BootstrapRunStartedAt",
                table: "Devices_BranchBoxes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BootstrapRunStatus",
                table: "Devices_BranchBoxes",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BootstrapRunWatermark",
                table: "Devices_BranchBoxes",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FinalWatermark",
                table: "Sync_BootstrapRuns");

            migrationBuilder.DropColumn(
                name: "BootstrapRunAppliedRecordCount",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "BootstrapRunAppliedSectionCount",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "BootstrapRunCurrentSectionName",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "BootstrapRunFailureCode",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "BootstrapRunLastAppliedAt",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "BootstrapRunPackageId",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "BootstrapRunStartedAt",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "BootstrapRunStatus",
                table: "Devices_BranchBoxes");

            migrationBuilder.DropColumn(
                name: "BootstrapRunWatermark",
                table: "Devices_BranchBoxes");
        }
    }
}
