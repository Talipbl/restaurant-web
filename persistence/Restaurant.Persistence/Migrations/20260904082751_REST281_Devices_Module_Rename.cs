using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <summary>
    /// bkz. REST-281 - cihaz ve şube kutusu varlıkları `restaurant.shared`'dan yeni
    /// `restaurant.devices` modülüne taşındı; tablo ön eki `Shared_` → `Devices_`, ve
    /// `SiteControllerBox` adı `BranchBox` oldu (ASP.NET'in "Controller"ıyla çakışıyordu).
    ///
    /// Bu migration EF'in ürettiği hâliyle DEĞİLDİR: scaffold DROP + CREATE üretmişti, ki bu
    /// tabloların içeriğini siler. Şema aynı kaldığı, yalnızca adlar değiştiği için elle
    /// RENAME'e çevrildi — kayıpsız ve geri alınabilir.
    /// </summary>
    public partial class REST281_Devices_Module_Rename : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Önce index'ler: tablo adı değişince index adı otomatik değişmez.
            migrationBuilder.RenameIndex(
                name: "IX_Shared_SiteControllerBoxes_TenantId_OrganizationUnitId_Active",
                newName: "IX_Devices_BranchBoxes_TenantId_OrganizationUnitId_Active",
                table: "Shared_SiteControllerBoxes");

            migrationBuilder.RenameIndex(
                name: "IX_Shared_SiteControllerEnrollmentTokens_BoxId",
                newName: "IX_Devices_BranchBoxEnrollmentTokens_BoxId",
                table: "Shared_SiteControllerEnrollmentTokens");

            migrationBuilder.RenameIndex(
                name: "IX_Shared_HardwareTerminals_BoxId",
                newName: "IX_Devices_HardwareTerminals_BoxId",
                table: "Shared_HardwareTerminals");

            migrationBuilder.RenameIndex(
                name: "IX_Shared_Devices_BoxId",
                newName: "IX_Devices_Devices_BoxId",
                table: "Shared_Devices");

            migrationBuilder.RenameIndex(
                name: "IX_Shared_DeviceCommands_TenantId_IdempotencyKey",
                newName: "IX_Devices_DeviceCommands_TenantId_IdempotencyKey",
                table: "Shared_DeviceCommands");

            migrationBuilder.RenameIndex(
                name: "IX_Shared_DeviceCommands_OU_Status_NextAttemptAt",
                newName: "IX_Devices_DeviceCommands_OU_Status_NextAttemptAt",
                table: "Shared_DeviceCommands");

            // Kolon: SiteControllerBoxId → BranchBoxId
            migrationBuilder.RenameColumn(
                name: "SiteControllerBoxId",
                table: "Shared_SiteControllerEnrollmentTokens",
                newName: "BranchBoxId");

            migrationBuilder.RenameColumn(
                name: "SiteControllerBoxId",
                table: "Shared_HardwareTerminals",
                newName: "BranchBoxId");

            migrationBuilder.RenameColumn(
                name: "SiteControllerBoxId",
                table: "Shared_Devices",
                newName: "BranchBoxId");

            // Tablolar
            migrationBuilder.RenameTable(
                name: "Shared_SiteControllerBoxes",
                newName: "Devices_BranchBoxes");

            migrationBuilder.RenameTable(
                name: "Shared_SiteControllerEnrollmentTokens",
                newName: "Devices_BranchBoxEnrollmentTokens");

            migrationBuilder.RenameTable(
                name: "Shared_HardwareTerminals",
                newName: "Devices_HardwareTerminals");

            migrationBuilder.RenameTable(
                name: "Shared_Devices",
                newName: "Devices_Devices");

            migrationBuilder.RenameTable(
                name: "Shared_DeviceCommands",
                newName: "Devices_DeviceCommands");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameTable(
                name: "Devices_BranchBoxes",
                newName: "Shared_SiteControllerBoxes");

            migrationBuilder.RenameTable(
                name: "Devices_BranchBoxEnrollmentTokens",
                newName: "Shared_SiteControllerEnrollmentTokens");

            migrationBuilder.RenameTable(
                name: "Devices_HardwareTerminals",
                newName: "Shared_HardwareTerminals");

            migrationBuilder.RenameTable(
                name: "Devices_Devices",
                newName: "Shared_Devices");

            migrationBuilder.RenameTable(
                name: "Devices_DeviceCommands",
                newName: "Shared_DeviceCommands");

            migrationBuilder.RenameColumn(
                name: "BranchBoxId",
                table: "Shared_SiteControllerEnrollmentTokens",
                newName: "SiteControllerBoxId");

            migrationBuilder.RenameColumn(
                name: "BranchBoxId",
                table: "Shared_HardwareTerminals",
                newName: "SiteControllerBoxId");

            migrationBuilder.RenameColumn(
                name: "BranchBoxId",
                table: "Shared_Devices",
                newName: "SiteControllerBoxId");

            migrationBuilder.RenameIndex(
                name: "IX_Devices_BranchBoxes_TenantId_OrganizationUnitId_Active",
                newName: "IX_Shared_SiteControllerBoxes_TenantId_OrganizationUnitId_Active",
                table: "Shared_SiteControllerBoxes");

            migrationBuilder.RenameIndex(
                name: "IX_Devices_BranchBoxEnrollmentTokens_BoxId",
                newName: "IX_Shared_SiteControllerEnrollmentTokens_BoxId",
                table: "Shared_SiteControllerEnrollmentTokens");

            migrationBuilder.RenameIndex(
                name: "IX_Devices_HardwareTerminals_BoxId",
                newName: "IX_Shared_HardwareTerminals_BoxId",
                table: "Shared_HardwareTerminals");

            migrationBuilder.RenameIndex(
                name: "IX_Devices_Devices_BoxId",
                newName: "IX_Shared_Devices_BoxId",
                table: "Shared_Devices");

            migrationBuilder.RenameIndex(
                name: "IX_Devices_DeviceCommands_TenantId_IdempotencyKey",
                newName: "IX_Shared_DeviceCommands_TenantId_IdempotencyKey",
                table: "Shared_DeviceCommands");

            migrationBuilder.RenameIndex(
                name: "IX_Devices_DeviceCommands_OU_Status_NextAttemptAt",
                newName: "IX_Shared_DeviceCommands_OU_Status_NextAttemptAt",
                table: "Shared_DeviceCommands");
        }
    }
}
