using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST_98_OrderLineLifecycle_And_StockTransactionOrderLineId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Inventory_ProcessedOrderEvents");

            migrationBuilder.AddColumn<decimal>(
                name: "Tip",
                table: "Order_Payments",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTime>(
                name: "FiredAt",
                table: "Order_OrderLines",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "Order_OrderLines",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "WasteReason",
                table: "Order_OrderLines",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WasteReasonNote",
                table: "Order_OrderLines",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OrderLineId",
                table: "Inventory_StockTransactions",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderLines_Status",
                table: "Order_OrderLines",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_StockTransactions_OrderLineId",
                table: "Inventory_StockTransactions",
                column: "OrderLineId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OrderLines_Status",
                table: "Order_OrderLines");

            migrationBuilder.DropIndex(
                name: "IX_StockTransactions_OrderLineId",
                table: "Inventory_StockTransactions");

            migrationBuilder.DropColumn(
                name: "Tip",
                table: "Order_Payments");

            migrationBuilder.DropColumn(
                name: "FiredAt",
                table: "Order_OrderLines");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "Order_OrderLines");

            migrationBuilder.DropColumn(
                name: "WasteReason",
                table: "Order_OrderLines");

            migrationBuilder.DropColumn(
                name: "WasteReasonNote",
                table: "Order_OrderLines");

            migrationBuilder.DropColumn(
                name: "OrderLineId",
                table: "Inventory_StockTransactions");

            migrationBuilder.CreateTable(
                name: "Inventory_ProcessedOrderEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EventType = table.Column<int>(type: "int", nullable: false),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Inventory_ProcessedOrderEvents", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Inventory_ProcessedOrderEvents_TenantId",
                table: "Inventory_ProcessedOrderEvents",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ProcessedOrderEvents_OrderId_EventType",
                table: "Inventory_ProcessedOrderEvents",
                columns: new[] { "OrderId", "EventType" },
                unique: true);
        }
    }
}
