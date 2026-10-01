using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Fix_RecipeItem_IngredientDefinition_ForeignKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Recipe_RecipeItems_Inventory_Ingredients_IngredientId",
                table: "Recipe_RecipeItems");

            migrationBuilder.AddForeignKey(
                name: "FK_Recipe_RecipeItems_Inventory_IngredientDefinitions_IngredientId",
                table: "Recipe_RecipeItems",
                column: "IngredientId",
                principalTable: "Inventory_IngredientDefinitions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Recipe_RecipeItems_Inventory_IngredientDefinitions_IngredientId",
                table: "Recipe_RecipeItems");

            migrationBuilder.AddForeignKey(
                name: "FK_Recipe_RecipeItems_Inventory_Ingredients_IngredientId",
                table: "Recipe_RecipeItems",
                column: "IngredientId",
                principalTable: "Inventory_Ingredients",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
