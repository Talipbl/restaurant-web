using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST355_InventoryEventPipeline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "GoodsReceiptLineKey",
                table: "Inventory_SupplierReturnLines",
                type: "uniqueidentifier",
                nullable: true);

            // Mevcut satırların her biri ayrı bir anahtar alır; boş GUID tekil indeksi aynı belgenin
            // ikinci satırında bozardı. Varsayılan yalnız doldurma içindir, indeksten sonra kaldırılır:
            // yeni satırın anahtarını uygulama üretir.
            migrationBuilder.AddColumn<Guid>(
                name: "LineKey",
                table: "Inventory_SupplierReturnLines",
                type: "uniqueidentifier",
                nullable: false,
                defaultValueSql: "NEWID()");

            migrationBuilder.AddColumn<Guid>(
                name: "LineKey",
                table: "Inventory_StockTransferLines",
                type: "uniqueidentifier",
                nullable: false,
                defaultValueSql: "NEWID()");

            migrationBuilder.AddColumn<string>(
                name: "BatchNumber",
                table: "Inventory_StockTransactions",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ExpirationDate",
                table: "Inventory_StockTransactions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "IngredientUnitCostAfter",
                table: "Inventory_StockTransactions",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LineKey",
                table: "Inventory_StockCountLines",
                type: "uniqueidentifier",
                nullable: false,
                defaultValueSql: "NEWID()");

            migrationBuilder.AddColumn<Guid>(
                name: "LineKey",
                table: "Inventory_ProductionOrderLines",
                type: "uniqueidentifier",
                nullable: false,
                defaultValueSql: "NEWID()");

            migrationBuilder.AddColumn<Guid>(
                name: "LineKey",
                table: "Inventory_GoodsReceiptLines",
                type: "uniqueidentifier",
                nullable: false,
                defaultValueSql: "NEWID()");

            migrationBuilder.CreateIndex(
                name: "IX_Inventory_SupplierReturnLines_SupplierReturnId_LineKey",
                table: "Inventory_SupplierReturnLines",
                columns: new[] { "SupplierReturnId", "LineKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Inventory_StockTransferLines_StockTransferId_LineKey",
                table: "Inventory_StockTransferLines",
                columns: new[] { "StockTransferId", "LineKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Inventory_StockCountLines_StockCountId_LineKey",
                table: "Inventory_StockCountLines",
                columns: new[] { "StockCountId", "LineKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Inventory_ProductionOrderLines_ProductionOrderId_LineKey",
                table: "Inventory_ProductionOrderLines",
                columns: new[] { "ProductionOrderId", "LineKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Inventory_GoodsReceiptLines_GoodsReceiptId_LineKey",
                table: "Inventory_GoodsReceiptLines",
                columns: new[] { "GoodsReceiptId", "LineKey" },
                unique: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "LineKey",
                table: "Inventory_SupplierReturnLines",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldDefaultValueSql: "NEWID()");

            migrationBuilder.AlterColumn<Guid>(
                name: "LineKey",
                table: "Inventory_StockTransferLines",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldDefaultValueSql: "NEWID()");

            migrationBuilder.AlterColumn<Guid>(
                name: "LineKey",
                table: "Inventory_StockCountLines",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldDefaultValueSql: "NEWID()");

            migrationBuilder.AlterColumn<Guid>(
                name: "LineKey",
                table: "Inventory_ProductionOrderLines",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldDefaultValueSql: "NEWID()");

            migrationBuilder.AlterColumn<Guid>(
                name: "LineKey",
                table: "Inventory_GoodsReceiptLines",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldDefaultValueSql: "NEWID()");

            // İade satırı mal kabul satırını yerel kimlikle gösterir; anahtar aynı veritabanındaki satırdan
            // kopyalanır. Betik tek batch olduğu için sütunu ekleyen komutla aynı batch'te derlenemez.
            migrationBuilder.Sql(@"EXEC(N'UPDATE r SET r.[GoodsReceiptLineKey] = g.[LineKey]
FROM [Inventory_SupplierReturnLines] r
INNER JOIN [Inventory_GoodsReceiptLines] g ON g.[Id] = r.[GoodsReceiptLineId]
WHERE r.[GoodsReceiptLineKey] IS NULL')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Inventory_SupplierReturnLines_SupplierReturnId_LineKey",
                table: "Inventory_SupplierReturnLines");

            migrationBuilder.DropIndex(
                name: "IX_Inventory_StockTransferLines_StockTransferId_LineKey",
                table: "Inventory_StockTransferLines");

            migrationBuilder.DropIndex(
                name: "IX_Inventory_StockCountLines_StockCountId_LineKey",
                table: "Inventory_StockCountLines");

            migrationBuilder.DropIndex(
                name: "IX_Inventory_ProductionOrderLines_ProductionOrderId_LineKey",
                table: "Inventory_ProductionOrderLines");

            migrationBuilder.DropIndex(
                name: "IX_Inventory_GoodsReceiptLines_GoodsReceiptId_LineKey",
                table: "Inventory_GoodsReceiptLines");

            migrationBuilder.DropColumn(
                name: "GoodsReceiptLineKey",
                table: "Inventory_SupplierReturnLines");

            migrationBuilder.DropColumn(
                name: "LineKey",
                table: "Inventory_SupplierReturnLines");

            migrationBuilder.DropColumn(
                name: "LineKey",
                table: "Inventory_StockTransferLines");

            migrationBuilder.DropColumn(
                name: "BatchNumber",
                table: "Inventory_StockTransactions");

            migrationBuilder.DropColumn(
                name: "ExpirationDate",
                table: "Inventory_StockTransactions");

            migrationBuilder.DropColumn(
                name: "IngredientUnitCostAfter",
                table: "Inventory_StockTransactions");

            migrationBuilder.DropColumn(
                name: "LineKey",
                table: "Inventory_StockCountLines");

            migrationBuilder.DropColumn(
                name: "LineKey",
                table: "Inventory_ProductionOrderLines");

            migrationBuilder.DropColumn(
                name: "LineKey",
                table: "Inventory_GoodsReceiptLines");
        }
    }
}
