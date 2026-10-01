using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST331_BranchBoxRollout : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Ring",
                table: "Devices_BranchBoxes",
                type: "int",
                nullable: false,
                defaultValue: 3);

            migrationBuilder.CreateTable(
                name: "Devices_BranchBoxDesiredStates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BranchBoxId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    ReleaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TargetVersion = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    Source = table.Column<int>(type: "int", nullable: true),
                    RolloutPlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsSecurityRequired = table.Column<bool>(type: "bit", nullable: false),
                    ApplyDeadline = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ChangedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReportedState = table.Column<int>(type: "int", nullable: true),
                    ReportedErrorCode = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    ReportedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devices_BranchBoxDesiredStates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Devices_BranchBoxReleases",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    PackageId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    RuntimeIdentifier = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    MinimumCurrentVersion = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    MaximumCurrentVersion = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    TargetSchemaVersion = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    PayloadSha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    PackageSha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    PackageSizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    SigningKeyId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    PublishedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    MinimumSyncProtocolVersion = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    ManifestJson = table.Column<string>(type: "nvarchar(max)", maxLength: 16384, nullable: false),
                    BlobName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    IsSecurityRequired = table.Column<bool>(type: "bit", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: true),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    DeleterId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devices_BranchBoxReleases", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Devices_BranchBoxRolloutAuditLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Operation = table.Column<int>(type: "int", nullable: false),
                    ReleaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RolloutPlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    BranchBoxId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    BoxTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    Detail = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devices_BranchBoxRolloutAuditLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Devices_BranchBoxRolloutPlans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    ReleaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TargetVersion = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ScopeTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CurrentRing = table.Column<int>(type: "int", nullable: true),
                    FailureThresholdPercent = table.Column<int>(type: "int", nullable: false),
                    ApplyDeadline = table.Column<DateTime>(type: "datetime2", nullable: true),
                    StartedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FinishedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    HaltedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    HaltReason = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    DeleterId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devices_BranchBoxRolloutPlans", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Devices_BranchBoxDesiredStates_BoxId",
                table: "Devices_BranchBoxDesiredStates",
                column: "BranchBoxId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Devices_BranchBoxDesiredStates_RolloutPlanId",
                table: "Devices_BranchBoxDesiredStates",
                column: "RolloutPlanId");

            migrationBuilder.CreateIndex(
                name: "IX_Devices_BranchBoxReleases_Version",
                table: "Devices_BranchBoxReleases",
                column: "Version",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Devices_BranchBoxRolloutAuditLogs_BoxId_CreationTime",
                table: "Devices_BranchBoxRolloutAuditLogs",
                columns: new[] { "BranchBoxId", "CreationTime" });

            migrationBuilder.CreateIndex(
                name: "IX_Devices_BranchBoxRolloutAuditLogs_PlanId_CreationTime",
                table: "Devices_BranchBoxRolloutAuditLogs",
                columns: new[] { "RolloutPlanId", "CreationTime" });

            migrationBuilder.CreateIndex(
                name: "IX_Devices_BranchBoxRolloutPlans_Status",
                table: "Devices_BranchBoxRolloutPlans",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Devices_BranchBoxDesiredStates");

            migrationBuilder.DropTable(
                name: "Devices_BranchBoxReleases");

            migrationBuilder.DropTable(
                name: "Devices_BranchBoxRolloutAuditLogs");

            migrationBuilder.DropTable(
                name: "Devices_BranchBoxRolloutPlans");

            migrationBuilder.DropColumn(
                name: "Ring",
                table: "Devices_BranchBoxes");
        }
    }
}
