using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Added_MultiOrganizationUnit_Support : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "Recipe_Recipes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OrganizationUnitId",
                table: "Product_Products",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "Product_Products",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "Product_ProductCategories",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OrganizationUnitId",
                table: "Inventory_StockTransactions",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "Inventory_StockTransactions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OrganizationUnitId",
                table: "Inventory_Ingredients",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "Inventory_Ingredients",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Recipe_Recipes_TenantId",
                table: "Recipe_Recipes",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Product_Products_TenantId_OrganizationUnitId",
                table: "Product_Products",
                columns: new[] { "TenantId", "OrganizationUnitId" });

            migrationBuilder.CreateIndex(
                name: "IX_Product_ProductCategories_TenantId",
                table: "Product_ProductCategories",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Inventory_Ingredients_TenantId_OrganizationUnitId",
                table: "Inventory_Ingredients",
                columns: new[] { "TenantId", "OrganizationUnitId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Recipe_Recipes_TenantId",
                table: "Recipe_Recipes");

            migrationBuilder.DropIndex(
                name: "IX_Product_Products_TenantId_OrganizationUnitId",
                table: "Product_Products");

            migrationBuilder.DropIndex(
                name: "IX_Product_ProductCategories_TenantId",
                table: "Product_ProductCategories");

            migrationBuilder.DropIndex(
                name: "IX_Inventory_Ingredients_TenantId_OrganizationUnitId",
                table: "Inventory_Ingredients");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "Recipe_Recipes");

            migrationBuilder.DropColumn(
                name: "OrganizationUnitId",
                table: "Product_Products");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "Product_Products");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "Product_ProductCategories");

            migrationBuilder.DropColumn(
                name: "OrganizationUnitId",
                table: "Inventory_StockTransactions");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "Inventory_StockTransactions");

            migrationBuilder.DropColumn(
                name: "OrganizationUnitId",
                table: "Inventory_Ingredients");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "Inventory_Ingredients");
        }
    }
}
