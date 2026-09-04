using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Added_RecipeSubRecipes_Removed_Recipe_Subrecipes_Json : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Subrecipes",
                table: "Recipe_Recipes");

            migrationBuilder.CreateTable(
                name: "Recipe_RecipeSubRecipes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubRecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsStockTracked = table.Column<bool>(type: "bit", nullable: false),
                    IngredientDefinitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    UnitCode = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    DisplayOrder = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Recipe_RecipeSubRecipes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Recipe_RecipeSubRecipes_Inventory_IngredientDefinitions_IngredientDefinitionId",
                        column: x => x.IngredientDefinitionId,
                        principalTable: "Inventory_IngredientDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Recipe_RecipeSubRecipes_Recipe_Recipes_RecipeId",
                        column: x => x.RecipeId,
                        principalTable: "Recipe_Recipes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Recipe_RecipeSubRecipes_Recipe_Recipes_SubRecipeId",
                        column: x => x.SubRecipeId,
                        principalTable: "Recipe_Recipes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeSubRecipes_IngredientDefinitionId",
                table: "Recipe_RecipeSubRecipes",
                column: "IngredientDefinitionId");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeSubRecipes_RecipeId",
                table: "Recipe_RecipeSubRecipes",
                column: "RecipeId");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeSubRecipes_SubRecipeId",
                table: "Recipe_RecipeSubRecipes",
                column: "SubRecipeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Recipe_RecipeSubRecipes");

            migrationBuilder.AddColumn<string>(
                name: "Subrecipes",
                table: "Recipe_Recipes",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");
        }
    }
}
