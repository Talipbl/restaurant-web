using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST353_StockTransactionLineKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OrderLineKey",
                table: "Inventory_StockTransactions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockTransactions_OrderLineKey",
                table: "Inventory_StockTransactions",
                column: "OrderLineKey");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_StockTransactions_OrderLineKey",
                table: "Inventory_StockTransactions");

            migrationBuilder.DropColumn(
                name: "OrderLineKey",
                table: "Inventory_StockTransactions");
        }
    }
}
