using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST356_DropSyncCommandPath : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Komut reddi kayıtları silinen komut gelen kutusuna bağlıdır ve türleri (0) artık tanımlı değildir.
            migrationBuilder.Sql("DELETE FROM [Sync_Exceptions] WHERE [InboxId] IS NOT NULL OR [Kind] = 0;");

            migrationBuilder.DropForeignKey(
                name: "FK_Sync_Exceptions_Sync_CommandInboxes_InboxId",
                table: "Sync_Exceptions");

            migrationBuilder.DropIndex(
                name: "IX_Sync_Exceptions_InboxId",
                table: "Sync_Exceptions");

            migrationBuilder.DropColumn(
                name: "InboxId",
                table: "Sync_Exceptions");

            migrationBuilder.DropTable(
                name: "Sync_CommandInboxes");

            migrationBuilder.DropTable(
                name: "Sync_Commands");
        }

        /// <inheritdoc />
        /// <remarks>Tabloları boş kurar; silinen komut kayıtları geri gelmez.</remarks>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "InboxId",
                table: "Sync_Exceptions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Sync_CommandInboxes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AggregateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Applied = table.Column<bool>(type: "bit", nullable: false),
                    BoxId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CloudReceivedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CommandId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    EnvelopeHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    EnvelopeJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ErrorCode = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    FirstAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PayloadJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ResultJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Seq = table.Column<long>(type: "bigint", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sync_CommandInboxes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Sync_Commands",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AggregateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AggregateType = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CatalogVersion = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CausationCommandId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CommandName = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DeleterId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    LastAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LeaseExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LeaseOwner = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    NextAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    OccurredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PayloadJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PayloadVersion = table.Column<int>(type: "int", nullable: false),
                    RetryCount = table.Column<int>(type: "int", nullable: false),
                    Seq = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TerminalId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sync_Commands", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Sync_Exceptions_InboxId",
                table: "Sync_Exceptions",
                column: "InboxId",
                unique: true,
                filter: "[InboxId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Sync_CommandInboxes_TenantId_CommandId",
                table: "Sync_CommandInboxes",
                columns: new[] { "TenantId", "CommandId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sync_CommandInboxes_TenantId_OrganizationUnitId_AggregateId_Seq",
                table: "Sync_CommandInboxes",
                columns: new[] { "TenantId", "OrganizationUnitId", "AggregateId", "Seq" });

            migrationBuilder.CreateIndex(
                name: "IX_Sync_CommandInboxes_TenantId_OrganizationUnitId_Seq",
                table: "Sync_CommandInboxes",
                columns: new[] { "TenantId", "OrganizationUnitId", "Seq" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sync_Commands_CausationCommandId",
                table: "Sync_Commands",
                column: "CausationCommandId");

            migrationBuilder.CreateIndex(
                name: "IX_Sync_Commands_TenantId_OU_Seq",
                table: "Sync_Commands",
                columns: new[] { "TenantId", "OrganizationUnitId", "Seq" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Sync_Commands_TenantId_OU_Status_Seq",
                table: "Sync_Commands",
                columns: new[] { "TenantId", "OrganizationUnitId", "Status", "Seq" });

            migrationBuilder.AddForeignKey(
                name: "FK_Sync_Exceptions_Sync_CommandInboxes_InboxId",
                table: "Sync_Exceptions",
                column: "InboxId",
                principalTable: "Sync_CommandInboxes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
