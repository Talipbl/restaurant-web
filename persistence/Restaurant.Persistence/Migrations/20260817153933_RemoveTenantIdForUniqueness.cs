using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveTenantIdForUniqueness : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Product_ProductVariants_TenantId_Code",
                table: "Product_ProductVariants");

            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_Code",
                table: "Product_Products");

            migrationBuilder.DropIndex(
                name: "IX_ProductCategories_TenantId_Code",
                table: "Product_ProductCategories");

            migrationBuilder.DropIndex(
                name: "IX_Product_ModifierGroups_TenantId_Code",
                table: "Product_ModifierGroups");

            migrationBuilder.DropIndex(
                name: "IX_Product_Menus_TenantId_Code",
                table: "Product_Menus");

            migrationBuilder.DropIndex(
                name: "IX_Product_Campaigns_TenantId_Code",
                table: "Product_Campaigns");

            migrationBuilder.DropIndex(
                name: "IX_Suppliers_TenantId_Code",
                table: "Inventory_Suppliers");

            migrationBuilder.DropIndex(
                name: "IX_StockTransfers_TenantId_TransferNumber",
                table: "Inventory_StockTransfers");

            migrationBuilder.DropIndex(
                name: "IX_StockCounts_TenantId_CountNumber",
                table: "Inventory_StockCounts");

            migrationBuilder.DropIndex(
                name: "IX_PurchaseOrders_TenantId_OrderNumber",
                table: "Inventory_PurchaseOrders");

            migrationBuilder.DropIndex(
                name: "IX_ProductionOrders_TenantId_ProductionNumber",
                table: "Inventory_ProductionOrders");

            migrationBuilder.DropIndex(
                name: "IX_IngredientDefinitions_TenantId_Code",
                table: "Inventory_IngredientDefinitions");

            migrationBuilder.DropColumn(
                name: "TenantIdForUniqueness",
                table: "Product_ProductVariants");

            migrationBuilder.DropColumn(
                name: "TenantIdForUniqueness",
                table: "Product_Products");

            migrationBuilder.DropColumn(
                name: "TenantIdForUniqueness",
                table: "Product_ProductCategories");

            migrationBuilder.DropColumn(
                name: "TenantIdForUniqueness",
                table: "Product_ModifierGroups");

            migrationBuilder.DropColumn(
                name: "TenantIdForUniqueness",
                table: "Product_Menus");

            migrationBuilder.DropColumn(
                name: "TenantIdForUniqueness",
                table: "Product_Campaigns");

            migrationBuilder.DropColumn(
                name: "TenantIdForUniqueness",
                table: "Inventory_Suppliers");

            migrationBuilder.DropColumn(
                name: "TenantIdForUniqueness",
                table: "Inventory_StockTransfers");

            migrationBuilder.DropColumn(
                name: "TenantIdForUniqueness",
                table: "Inventory_StockCounts");

            migrationBuilder.DropColumn(
                name: "TenantIdForUniqueness",
                table: "Inventory_PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "TenantIdForUniqueness",
                table: "Inventory_ProductionOrders");

            migrationBuilder.DropColumn(
                name: "TenantIdForUniqueness",
                table: "Inventory_IngredientDefinitions");

            migrationBuilder.CreateIndex(
                name: "IX_Product_ProductVariants_TenantId_Code",
                table: "Product_ProductVariants",
                columns: new[] { "TenantId", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_Code",
                table: "Product_Products",
                columns: new[] { "TenantId", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_ProductCategories_TenantId_Code",
                table: "Product_ProductCategories",
                columns: new[] { "TenantId", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Product_ModifierGroups_TenantId_Code",
                table: "Product_ModifierGroups",
                columns: new[] { "TenantId", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Product_Menus_TenantId_Code",
                table: "Product_Menus",
                columns: new[] { "TenantId", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Product_Campaigns_TenantId_Code",
                table: "Product_Campaigns",
                columns: new[] { "TenantId", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Suppliers_TenantId_Code",
                table: "Inventory_Suppliers",
                columns: new[] { "TenantId", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_TenantId_TransferNumber",
                table: "Inventory_StockTransfers",
                columns: new[] { "TenantId", "TransferNumber" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_StockCounts_TenantId_CountNumber",
                table: "Inventory_StockCounts",
                columns: new[] { "TenantId", "CountNumber" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrders_TenantId_OrderNumber",
                table: "Inventory_PurchaseOrders",
                columns: new[] { "TenantId", "OrderNumber" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_TenantId_ProductionNumber",
                table: "Inventory_ProductionOrders",
                columns: new[] { "TenantId", "ProductionNumber" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_IngredientDefinitions_TenantId_Code",
                table: "Inventory_IngredientDefinitions",
                columns: new[] { "TenantId", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Product_ProductVariants_TenantId_Code",
                table: "Product_ProductVariants");

            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_Code",
                table: "Product_Products");

            migrationBuilder.DropIndex(
                name: "IX_ProductCategories_TenantId_Code",
                table: "Product_ProductCategories");

            migrationBuilder.DropIndex(
                name: "IX_Product_ModifierGroups_TenantId_Code",
                table: "Product_ModifierGroups");

            migrationBuilder.DropIndex(
                name: "IX_Product_Menus_TenantId_Code",
                table: "Product_Menus");

            migrationBuilder.DropIndex(
                name: "IX_Product_Campaigns_TenantId_Code",
                table: "Product_Campaigns");

            migrationBuilder.DropIndex(
                name: "IX_Suppliers_TenantId_Code",
                table: "Inventory_Suppliers");

            migrationBuilder.DropIndex(
                name: "IX_StockTransfers_TenantId_TransferNumber",
                table: "Inventory_StockTransfers");

            migrationBuilder.DropIndex(
                name: "IX_StockCounts_TenantId_CountNumber",
                table: "Inventory_StockCounts");

            migrationBuilder.DropIndex(
                name: "IX_PurchaseOrders_TenantId_OrderNumber",
                table: "Inventory_PurchaseOrders");

            migrationBuilder.DropIndex(
                name: "IX_ProductionOrders_TenantId_ProductionNumber",
                table: "Inventory_ProductionOrders");

            migrationBuilder.DropIndex(
                name: "IX_IngredientDefinitions_TenantId_Code",
                table: "Inventory_IngredientDefinitions");

            migrationBuilder.AddColumn<Guid>(
                name: "TenantIdForUniqueness",
                table: "Product_ProductVariants",
                type: "uniqueidentifier",
                nullable: false,
                computedColumnSql: "COALESCE([TenantId], '00000000-0000-0000-0000-000000000000')",
                stored: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantIdForUniqueness",
                table: "Product_Products",
                type: "uniqueidentifier",
                nullable: false,
                computedColumnSql: "COALESCE([TenantId], '00000000-0000-0000-0000-000000000000')",
                stored: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantIdForUniqueness",
                table: "Product_ProductCategories",
                type: "uniqueidentifier",
                nullable: false,
                computedColumnSql: "COALESCE([TenantId], '00000000-0000-0000-0000-000000000000')",
                stored: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantIdForUniqueness",
                table: "Product_ModifierGroups",
                type: "uniqueidentifier",
                nullable: false,
                computedColumnSql: "COALESCE([TenantId], '00000000-0000-0000-0000-000000000000')",
                stored: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantIdForUniqueness",
                table: "Product_Menus",
                type: "uniqueidentifier",
                nullable: false,
                computedColumnSql: "COALESCE([TenantId], '00000000-0000-0000-0000-000000000000')",
                stored: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantIdForUniqueness",
                table: "Product_Campaigns",
                type: "uniqueidentifier",
                nullable: false,
                computedColumnSql: "COALESCE([TenantId], '00000000-0000-0000-0000-000000000000')",
                stored: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantIdForUniqueness",
                table: "Inventory_Suppliers",
                type: "uniqueidentifier",
                nullable: false,
                computedColumnSql: "COALESCE([TenantId], '00000000-0000-0000-0000-000000000000')",
                stored: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantIdForUniqueness",
                table: "Inventory_StockTransfers",
                type: "uniqueidentifier",
                nullable: false,
                computedColumnSql: "COALESCE([TenantId], '00000000-0000-0000-0000-000000000000')",
                stored: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantIdForUniqueness",
                table: "Inventory_StockCounts",
                type: "uniqueidentifier",
                nullable: false,
                computedColumnSql: "COALESCE([TenantId], '00000000-0000-0000-0000-000000000000')",
                stored: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantIdForUniqueness",
                table: "Inventory_PurchaseOrders",
                type: "uniqueidentifier",
                nullable: false,
                computedColumnSql: "COALESCE([TenantId], '00000000-0000-0000-0000-000000000000')",
                stored: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantIdForUniqueness",
                table: "Inventory_ProductionOrders",
                type: "uniqueidentifier",
                nullable: false,
                computedColumnSql: "COALESCE([TenantId], '00000000-0000-0000-0000-000000000000')",
                stored: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantIdForUniqueness",
                table: "Inventory_IngredientDefinitions",
                type: "uniqueidentifier",
                nullable: false,
                computedColumnSql: "COALESCE([TenantId], '00000000-0000-0000-0000-000000000000')",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_Product_ProductVariants_TenantId_Code",
                table: "Product_ProductVariants",
                columns: new[] { "TenantIdForUniqueness", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_Code",
                table: "Product_Products",
                columns: new[] { "TenantIdForUniqueness", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_ProductCategories_TenantId_Code",
                table: "Product_ProductCategories",
                columns: new[] { "TenantIdForUniqueness", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Product_ModifierGroups_TenantId_Code",
                table: "Product_ModifierGroups",
                columns: new[] { "TenantIdForUniqueness", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Product_Menus_TenantId_Code",
                table: "Product_Menus",
                columns: new[] { "TenantIdForUniqueness", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Product_Campaigns_TenantId_Code",
                table: "Product_Campaigns",
                columns: new[] { "TenantIdForUniqueness", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Suppliers_TenantId_Code",
                table: "Inventory_Suppliers",
                columns: new[] { "TenantIdForUniqueness", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_TenantId_TransferNumber",
                table: "Inventory_StockTransfers",
                columns: new[] { "TenantIdForUniqueness", "TransferNumber" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_StockCounts_TenantId_CountNumber",
                table: "Inventory_StockCounts",
                columns: new[] { "TenantIdForUniqueness", "CountNumber" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrders_TenantId_OrderNumber",
                table: "Inventory_PurchaseOrders",
                columns: new[] { "TenantIdForUniqueness", "OrderNumber" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_TenantId_ProductionNumber",
                table: "Inventory_ProductionOrders",
                columns: new[] { "TenantIdForUniqueness", "ProductionNumber" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_IngredientDefinitions_TenantId_Code",
                table: "Inventory_IngredientDefinitions",
                columns: new[] { "TenantIdForUniqueness", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");
        }
    }
}
