using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST176_StockTransferLine_BatchAllocations_And_GoodsReceiptLine_Batch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SourceBatchAllocationsJson",
                table: "Inventory_StockTransferLines",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BatchNumber",
                table: "Inventory_GoodsReceiptLines",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ExpirationDate",
                table: "Inventory_GoodsReceiptLines",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SourceBatchAllocationsJson",
                table: "Inventory_StockTransferLines");

            migrationBuilder.DropColumn(
                name: "BatchNumber",
                table: "Inventory_GoodsReceiptLines");

            migrationBuilder.DropColumn(
                name: "ExpirationDate",
                table: "Inventory_GoodsReceiptLines");
        }
    }
}
