using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Add_TenantScoped_Unique_Code_Indexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_Code",
                table: "Product_Products");

            migrationBuilder.DropIndex(
                name: "IX_ProductCategories_Code",
                table: "Product_ProductCategories");

            migrationBuilder.DropIndex(
                name: "IX_Suppliers_Code",
                table: "Inventory_Suppliers");

            migrationBuilder.DropIndex(
                name: "IX_Ingredients_IngredientDefinitionId_OrganizationUnitId",
                table: "Inventory_Ingredients");

            migrationBuilder.DropIndex(
                name: "IX_IngredientDefinitions_Code",
                table: "Inventory_IngredientDefinitions");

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
                table: "Inventory_Suppliers",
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
                name: "IX_Suppliers_TenantId_Code",
                table: "Inventory_Suppliers",
                columns: new[] { "TenantIdForUniqueness", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Ingredients_IngredientDefinitionId_OrganizationUnitId",
                table: "Inventory_Ingredients",
                columns: new[] { "IngredientDefinitionId", "OrganizationUnitId" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_IngredientDefinitions_TenantId_Code",
                table: "Inventory_IngredientDefinitions",
                columns: new[] { "TenantIdForUniqueness", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_Code",
                table: "Product_Products");

            migrationBuilder.DropIndex(
                name: "IX_ProductCategories_TenantId_Code",
                table: "Product_ProductCategories");

            migrationBuilder.DropIndex(
                name: "IX_Suppliers_TenantId_Code",
                table: "Inventory_Suppliers");

            migrationBuilder.DropIndex(
                name: "IX_Ingredients_IngredientDefinitionId_OrganizationUnitId",
                table: "Inventory_Ingredients");

            migrationBuilder.DropIndex(
                name: "IX_IngredientDefinitions_TenantId_Code",
                table: "Inventory_IngredientDefinitions");

            migrationBuilder.DropColumn(
                name: "TenantIdForUniqueness",
                table: "Product_Products");

            migrationBuilder.DropColumn(
                name: "TenantIdForUniqueness",
                table: "Product_ProductCategories");

            migrationBuilder.DropColumn(
                name: "TenantIdForUniqueness",
                table: "Inventory_Suppliers");

            migrationBuilder.DropColumn(
                name: "TenantIdForUniqueness",
                table: "Inventory_IngredientDefinitions");

            migrationBuilder.CreateIndex(
                name: "IX_Products_Code",
                table: "Product_Products",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProductCategories_Code",
                table: "Product_ProductCategories",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Suppliers_Code",
                table: "Inventory_Suppliers",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Ingredients_IngredientDefinitionId_OrganizationUnitId",
                table: "Inventory_Ingredients",
                columns: new[] { "IngredientDefinitionId", "OrganizationUnitId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IngredientDefinitions_Code",
                table: "Inventory_IngredientDefinitions",
                column: "Code",
                unique: true);
        }
    }
}
