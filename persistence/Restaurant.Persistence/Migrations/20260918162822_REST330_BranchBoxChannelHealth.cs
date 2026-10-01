using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST330_BranchBoxChannelHealth : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Devices_BranchBoxChannelHealthHistories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BranchBoxId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Channel = table.Column<int>(type: "int", nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PreviousErrorCode = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    ErrorCode = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    ErrorSummary = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    CorrelationId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    DeadLetterCount = table.Column<int>(type: "int", nullable: false),
                    FullResyncRequired = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devices_BranchBoxChannelHealthHistories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Devices_BranchBoxChannelHealths",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BranchBoxId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Channel = table.Column<int>(type: "int", nullable: false),
                    CapabilityVersion = table.Column<int>(type: "int", nullable: false),
                    AppliedVersion = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    AppliedSequence = table.Column<long>(type: "bigint", nullable: true),
                    Generation = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LastAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastSuccessAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AgeSeconds = table.Column<long>(type: "bigint", nullable: true),
                    ConsecutiveFailureCount = table.Column<int>(type: "int", nullable: false),
                    ErrorCode = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    ErrorSummary = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    CorrelationId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ErrorSince = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PendingCount = table.Column<int>(type: "int", nullable: false),
                    OldestPendingAgeSeconds = table.Column<long>(type: "bigint", nullable: true),
                    DeadLetterCount = table.Column<int>(type: "int", nullable: false),
                    FullResyncRequired = table.Column<bool>(type: "bit", nullable: false),
                    ReportedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ServedTargetVersion = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    ServedTargetAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Devices_BranchBoxChannelHealths", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Devices_BranchBoxChannelHealthHistories_Box_Channel_OccurredAt",
                table: "Devices_BranchBoxChannelHealthHistories",
                columns: new[] { "BranchBoxId", "Channel", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Devices_BranchBoxChannelHealths_BoxId",
                table: "Devices_BranchBoxChannelHealths",
                column: "BranchBoxId");

            migrationBuilder.CreateIndex(
                name: "IX_Devices_BranchBoxChannelHealths_Tenant_Ou_Box_Channel",
                table: "Devices_BranchBoxChannelHealths",
                columns: new[] { "TenantId", "OrganizationUnitId", "BranchBoxId", "Channel" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Devices_BranchBoxChannelHealthHistories");

            migrationBuilder.DropTable(
                name: "Devices_BranchBoxChannelHealths");
        }
    }
}
