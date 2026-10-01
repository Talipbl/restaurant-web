using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST322_CutoverAuthorization_And_HostAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // bkz. REST-322 - varsayılan ELLE 1 (Tenant) yapıldı; EF 0 üretmişti ve 0 enum'da
            // tanımsız bir değer. REST-321'de yazılmış satırların hepsi host yüzeyleri
            // açılmadan önce oluştu, yani fiilen kiracı tarafıdır — geriye doldurmanın doğru
            // değeri budur ve ayrı bir UPDATE gerektirmez.
            migrationBuilder.AddColumn<int>(
                name: "ActorSide",
                table: "Devices_BranchBoxLifecycleAuditLogs",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<Guid>(
                name: "BootstrapPackageId",
                table: "Devices_BranchBoxLifecycleAuditLogs",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CutoverAuthorizationId",
                table: "Devices_BranchBoxLifecycleAuditLogs",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Sync_BranchBoxCutoverAuthorizations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BranchBoxId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApprovedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApprovedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    BoundPackageId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    BoundAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ConsumedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RevokedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RevokeReason = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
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
                    table.PrimaryKey("PK_Sync_BranchBoxCutoverAuthorizations", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Sync_BranchBoxCutoverAuthorizations_OrganizationUnitId_ApprovedAt",
                table: "Sync_BranchBoxCutoverAuthorizations",
                columns: new[] { "OrganizationUnitId", "ApprovedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Sync_BranchBoxCutoverAuthorizations_TenantId_BranchBoxId_Open",
                table: "Sync_BranchBoxCutoverAuthorizations",
                columns: new[] { "TenantId", "BranchBoxId" },
                unique: true,
                filter: "[IsDeleted] = 0 AND [ConsumedAt] IS NULL AND [RevokedAt] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Sync_BranchBoxCutoverAuthorizations");

            migrationBuilder.DropColumn(
                name: "ActorSide",
                table: "Devices_BranchBoxLifecycleAuditLogs");

            migrationBuilder.DropColumn(
                name: "BootstrapPackageId",
                table: "Devices_BranchBoxLifecycleAuditLogs");

            migrationBuilder.DropColumn(
                name: "CutoverAuthorizationId",
                table: "Devices_BranchBoxLifecycleAuditLogs");
        }
    }
}
