using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST349_DownstreamTolerance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LastSyncedSoftwareVersion",
                table: "Sync_IdentitySyncStates",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastSyncedSoftwareVersion",
                table: "Sync_DefinitionSyncStates",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastSyncedSoftwareVersion",
                table: "Sync_ConfigurationSyncStates",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastSyncedSoftwareVersion",
                table: "Sync_CatalogSyncStates",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SkippedRecordCount",
                table: "Devices_BranchBoxChannelHealths",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "UnknownEnumRecordCount",
                table: "Devices_BranchBoxChannelHealths",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastSyncedSoftwareVersion",
                table: "Sync_IdentitySyncStates");

            migrationBuilder.DropColumn(
                name: "LastSyncedSoftwareVersion",
                table: "Sync_DefinitionSyncStates");

            migrationBuilder.DropColumn(
                name: "LastSyncedSoftwareVersion",
                table: "Sync_ConfigurationSyncStates");

            migrationBuilder.DropColumn(
                name: "LastSyncedSoftwareVersion",
                table: "Sync_CatalogSyncStates");

            migrationBuilder.DropColumn(
                name: "SkippedRecordCount",
                table: "Devices_BranchBoxChannelHealths");

            migrationBuilder.DropColumn(
                name: "UnknownEnumRecordCount",
                table: "Devices_BranchBoxChannelHealths");
        }
    }
}
