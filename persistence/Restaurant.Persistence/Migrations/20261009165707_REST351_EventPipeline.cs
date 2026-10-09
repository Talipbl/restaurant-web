using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST351_EventPipeline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Sync_Exceptions_InboxId",
                table: "Sync_Exceptions");

            migrationBuilder.AlterColumn<Guid>(
                name: "InboxId",
                table: "Sync_Exceptions",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AddColumn<string>(
                name: "Detail",
                table: "Sync_Exceptions",
                type: "nvarchar(1024)",
                maxLength: 1024,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EventInboxId",
                table: "Sync_Exceptions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "Sync_Exceptions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Mevcut satırların her biri ayrı bir anahtar alır; boş GUID tekil indeksi aynı siparişin
            // ikinci satırında bozardı. Varsayılan yalnız doldurma içindir, indeksten sonra kaldırılır:
            // yeni satırın anahtarını uygulama üretir.
            migrationBuilder.AddColumn<Guid>(
                name: "LineKey",
                table: "Order_OrderLines",
                type: "uniqueidentifier",
                nullable: false,
                defaultValueSql: "NEWID()");

            migrationBuilder.CreateTable(
                name: "Sync_EventInboxes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BoxId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StreamId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    StreamSeq = table.Column<long>(type: "bigint", nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    SchemaVersion = table.Column<int>(type: "int", nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PayloadHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    BodyJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ErrorCode = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    FirstAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AppliedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sync_EventInboxes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Sync_EventOutboxes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StreamId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    StreamSeq = table.Column<long>(type: "bigint", nullable: false),
                    EventType = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    SchemaVersion = table.Column<int>(type: "int", nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TerminalId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CausationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PayloadHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    BodyJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SentAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sync_EventOutboxes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Sync_Exceptions_EventInboxId_Kind",
                table: "Sync_Exceptions",
                columns: new[] { "EventInboxId", "Kind" },
                unique: true,
                filter: "[EventInboxId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Sync_Exceptions_InboxId",
                table: "Sync_Exceptions",
                column: "InboxId",
                unique: true,
                filter: "[InboxId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Order_OrderLines_OrderId_LineKey",
                table: "Order_OrderLines",
                columns: new[] { "OrderId", "LineKey" },
                unique: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "LineKey",
                table: "Order_OrderLines",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldDefaultValueSql: "NEWID()");

            migrationBuilder.CreateIndex(
                name: "IX_Sync_EventInboxes_TenantId_EventId",
                table: "Sync_EventInboxes",
                columns: new[] { "TenantId", "EventId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sync_EventInboxes_TenantId_OrganizationUnitId_StreamId_StreamSeq",
                table: "Sync_EventInboxes",
                columns: new[] { "TenantId", "OrganizationUnitId", "StreamId", "StreamSeq" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sync_EventOutboxes_TenantId_OrganizationUnitId_Status_StreamId_StreamSeq",
                table: "Sync_EventOutboxes",
                columns: new[] { "TenantId", "OrganizationUnitId", "Status", "StreamId", "StreamSeq" });

            migrationBuilder.CreateIndex(
                name: "IX_Sync_EventOutboxes_TenantId_OrganizationUnitId_StreamId_StreamSeq",
                table: "Sync_EventOutboxes",
                columns: new[] { "TenantId", "OrganizationUnitId", "StreamId", "StreamSeq" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Sync_Exceptions_Sync_EventInboxes_EventInboxId",
                table: "Sync_Exceptions",
                column: "EventInboxId",
                principalTable: "Sync_EventInboxes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Sync_Exceptions_Sync_EventInboxes_EventInboxId",
                table: "Sync_Exceptions");

            migrationBuilder.DropTable(
                name: "Sync_EventInboxes");

            migrationBuilder.DropTable(
                name: "Sync_EventOutboxes");

            migrationBuilder.DropIndex(
                name: "IX_Sync_Exceptions_EventInboxId_Kind",
                table: "Sync_Exceptions");

            migrationBuilder.DropIndex(
                name: "IX_Sync_Exceptions_InboxId",
                table: "Sync_Exceptions");

            migrationBuilder.DropIndex(
                name: "IX_Order_OrderLines_OrderId_LineKey",
                table: "Order_OrderLines");

            migrationBuilder.DropColumn(
                name: "Detail",
                table: "Sync_Exceptions");

            migrationBuilder.DropColumn(
                name: "EventInboxId",
                table: "Sync_Exceptions");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "Sync_Exceptions");

            migrationBuilder.DropColumn(
                name: "LineKey",
                table: "Order_OrderLines");

            migrationBuilder.AlterColumn<Guid>(
                name: "InboxId",
                table: "Sync_Exceptions",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Sync_Exceptions_InboxId",
                table: "Sync_Exceptions",
                column: "InboxId",
                unique: true);
        }
    }
}
