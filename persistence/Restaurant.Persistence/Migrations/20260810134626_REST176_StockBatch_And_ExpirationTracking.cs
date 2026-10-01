using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST176_StockBatch_And_ExpirationTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "BatchId",
                table: "Inventory_StockTransactions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Inventory_StockBatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BatchNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ExpirationDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false, defaultValue: 0m),
                    ReceivedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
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
                    table.PrimaryKey("PK_Inventory_StockBatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Inventory_StockBatches_Inventory_Ingredients_IngredientId",
                        column: x => x.IngredientId,
                        principalTable: "Inventory_Ingredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StockTransactions_BatchId",
                table: "Inventory_StockTransactions",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_StockBatches_IngredientId_BatchNumber_ExpirationDate",
                table: "Inventory_StockBatches",
                columns: new[] { "IngredientId", "BatchNumber", "ExpirationDate" });

            migrationBuilder.CreateIndex(
                name: "IX_StockBatches_IngredientId_ExpirationDate",
                table: "Inventory_StockBatches",
                columns: new[] { "IngredientId", "ExpirationDate" });

            migrationBuilder.CreateIndex(
                name: "IX_StockBatches_OrganizationUnitId_ExpirationDate",
                table: "Inventory_StockBatches",
                columns: new[] { "OrganizationUnitId", "ExpirationDate" });

            migrationBuilder.AddForeignKey(
                name: "FK_Inventory_StockTransactions_Inventory_StockBatches_BatchId",
                table: "Inventory_StockTransactions",
                column: "BatchId",
                principalTable: "Inventory_StockBatches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Inventory_StockTransactions_Inventory_StockBatches_BatchId",
                table: "Inventory_StockTransactions");

            migrationBuilder.DropTable(
                name: "Inventory_StockBatches");

            migrationBuilder.DropIndex(
                name: "IX_StockTransactions_BatchId",
                table: "Inventory_StockTransactions");

            migrationBuilder.DropColumn(
                name: "BatchId",
                table: "Inventory_StockTransactions");
        }
    }
}
