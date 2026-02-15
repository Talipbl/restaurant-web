using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Web.Migrations
{
    /// <inheritdoc />
    public partial class Initialize : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IngredientUnitConversions");

            migrationBuilder.CreateTable(
                name: "Inventory_IngredientUnitConversions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UnitCode = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    UnitName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    UnitType = table.Column<int>(type: "int", nullable: false),
                    ConversionFactor = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    IsForPurchase = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    IsForRecipe = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Inventory_IngredientUnitConversions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Inventory_IngredientUnitConversions_Inventory_Ingredients_IngredientId",
                        column: x => x.IngredientId,
                        principalTable: "Inventory_Ingredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IngredientUnitConversions_IngredientId",
                table: "Inventory_IngredientUnitConversions",
                column: "IngredientId");

            migrationBuilder.AddForeignKey(
                name: "FK_Recipe_RecipeItems_Inventory_Ingredients_IngredientId",
                table: "Recipe_RecipeItems",
                column: "IngredientId",
                principalTable: "Inventory_Ingredients",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Recipe_Recipes_Product_Products_ProductId",
                table: "Recipe_Recipes",
                column: "ProductId",
                principalTable: "Product_Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Recipe_RecipeItems_Inventory_Ingredients_IngredientId",
                table: "Recipe_RecipeItems");

            migrationBuilder.DropForeignKey(
                name: "FK_Recipe_Recipes_Product_Products_ProductId",
                table: "Recipe_Recipes");

            migrationBuilder.DropTable(
                name: "Inventory_IngredientUnitConversions");

            migrationBuilder.CreateTable(
                name: "IngredientUnitConversions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ConversionFactor = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsForPurchase = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    IsForRecipe = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    UnitCode = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    UnitName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    UnitType = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IngredientUnitConversions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IngredientUnitConversions_Inventory_Ingredients_IngredientId",
                        column: x => x.IngredientId,
                        principalTable: "Inventory_Ingredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IngredientUnitConversions_IngredientId",
                table: "IngredientUnitConversions",
                column: "IngredientId");
        }
    }
}
