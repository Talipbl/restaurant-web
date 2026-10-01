using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST328_TransactionalChangeFeed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "FeedGeneration",
                table: "Sync_IdentitySyncStates",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "LastAppliedSequence",
                table: "Sync_IdentitySyncStates",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FeedGeneration",
                table: "Sync_CatalogSyncStates",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "LastAppliedSequence",
                table: "Sync_CatalogSyncStates",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Sync_ChangeFeedCheckpoints",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BoxId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Channel = table.Column<int>(type: "int", nullable: false),
                    Generation = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LastAcknowledgedSequence = table.Column<long>(type: "bigint", nullable: false),
                    LastAcknowledgedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sync_ChangeFeedCheckpoints", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Sync_ChangeFeedEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Channel = table.Column<int>(type: "int", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    OutboxId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProjectionKind = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ProjectionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Operation = table.Column<int>(type: "int", nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sync_ChangeFeedEntries", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Sync_ChangeFeedInboxes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Channel = table.Column<int>(type: "int", nullable: false),
                    FeedEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    AppliedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sync_ChangeFeedInboxes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Sync_ChangeFeedStreams",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Channel = table.Column<int>(type: "int", nullable: false),
                    Generation = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LastSequence = table.Column<long>(type: "bigint", nullable: false),
                    MinRetainedSequence = table.Column<long>(type: "bigint", nullable: false),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sync_ChangeFeedStreams", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Sync_ChangeOutboxes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Channel = table.Column<int>(type: "int", nullable: false),
                    ProjectionKind = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ProjectionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Operation = table.Column<int>(type: "int", nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ProcessedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LeaseExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LeaseOwner = table.Column<string>(type: "nvarchar(96)", maxLength: 96, nullable: true),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sync_ChangeOutboxes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Sync_ChangeFeedCheckpoints_Box_Channel",
                table: "Sync_ChangeFeedCheckpoints",
                columns: new[] { "BoxId", "Channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sync_ChangeFeedCheckpoints_TenantId_OrganizationUnitId_Channel_LastAcknowledgedSequence",
                table: "Sync_ChangeFeedCheckpoints",
                columns: new[] { "TenantId", "OrganizationUnitId", "Channel", "LastAcknowledgedSequence" });

            migrationBuilder.CreateIndex(
                name: "IX_Sync_ChangeFeedEntries_Outbox_OU",
                table: "Sync_ChangeFeedEntries",
                columns: new[] { "OutboxId", "OrganizationUnitId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sync_ChangeFeedEntries_Stream_Sequence",
                table: "Sync_ChangeFeedEntries",
                columns: new[] { "TenantId", "OrganizationUnitId", "Channel", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sync_ChangeFeedInboxes_Entry",
                table: "Sync_ChangeFeedInboxes",
                columns: new[] { "TenantId", "OrganizationUnitId", "Channel", "FeedEntryId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sync_ChangeFeedInboxes_TenantId_OrganizationUnitId_Channel_Sequence",
                table: "Sync_ChangeFeedInboxes",
                columns: new[] { "TenantId", "OrganizationUnitId", "Channel", "Sequence" });

            migrationBuilder.CreateIndex(
                name: "IX_Sync_ChangeFeedStreams_TenantId_OU_Channel",
                table: "Sync_ChangeFeedStreams",
                columns: new[] { "TenantId", "OrganizationUnitId", "Channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sync_ChangeOutboxes_Pending",
                table: "Sync_ChangeOutboxes",
                columns: new[] { "ProcessedAt", "LeaseExpiresAt", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Sync_ChangeOutboxes_TenantId_Channel_ProjectionKind_ProjectionId",
                table: "Sync_ChangeOutboxes",
                columns: new[] { "TenantId", "Channel", "ProjectionKind", "ProjectionId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Sync_ChangeFeedCheckpoints");

            migrationBuilder.DropTable(
                name: "Sync_ChangeFeedEntries");

            migrationBuilder.DropTable(
                name: "Sync_ChangeFeedInboxes");

            migrationBuilder.DropTable(
                name: "Sync_ChangeFeedStreams");

            migrationBuilder.DropTable(
                name: "Sync_ChangeOutboxes");

            migrationBuilder.DropColumn(
                name: "FeedGeneration",
                table: "Sync_IdentitySyncStates");

            migrationBuilder.DropColumn(
                name: "LastAppliedSequence",
                table: "Sync_IdentitySyncStates");

            migrationBuilder.DropColumn(
                name: "FeedGeneration",
                table: "Sync_CatalogSyncStates");

            migrationBuilder.DropColumn(
                name: "LastAppliedSequence",
                table: "Sync_CatalogSyncStates");
        }
    }
}
