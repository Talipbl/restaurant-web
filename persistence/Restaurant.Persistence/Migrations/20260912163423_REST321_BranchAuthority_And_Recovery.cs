using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST321_BranchAuthority_And_Recovery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ActiveBranchBoxId",
                table: "Shared_BranchOperationStates",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BranchAuthorityActivatedAt",
                table: "Shared_BranchOperationStates",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RecoveryReason",
                table: "Shared_BranchOperationStates",
                type: "nvarchar(512)",
                maxLength: 512,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RecoveryRequiredAt",
                table: "Shared_BranchOperationStates",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsEmergencyRevoked",
                table: "Devices_BranchBoxes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "Devices_BranchBoxLifecycleAuditLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BranchBoxId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Operation = table.Column<int>(type: "int", nullable: false),
                    IsSuccessful = table.Column<bool>(type: "bit", nullable: false),
                    FailureCode = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devices_BranchBoxLifecycleAuditLogs", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Devices_BranchBoxLifecycleAuditLogs_BranchBoxId_CreationTime",
                table: "Devices_BranchBoxLifecycleAuditLogs",
                columns: new[] { "BranchBoxId", "CreationTime" });

            migrationBuilder.CreateIndex(
                name: "IX_Devices_BranchBoxLifecycleAuditLogs_OrganizationUnitId_CreationTime",
                table: "Devices_BranchBoxLifecycleAuditLogs",
                columns: new[] { "OrganizationUnitId", "CreationTime" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Devices_BranchBoxLifecycleAuditLogs");

            migrationBuilder.DropColumn(
                name: "ActiveBranchBoxId",
                table: "Shared_BranchOperationStates");

            migrationBuilder.DropColumn(
                name: "BranchAuthorityActivatedAt",
                table: "Shared_BranchOperationStates");

            migrationBuilder.DropColumn(
                name: "RecoveryReason",
                table: "Shared_BranchOperationStates");

            migrationBuilder.DropColumn(
                name: "RecoveryRequiredAt",
                table: "Shared_BranchOperationStates");

            migrationBuilder.DropColumn(
                name: "IsEmergencyRevoked",
                table: "Devices_BranchBoxes");
        }
    }
}
