using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST202_Recipe_Output_Polymorphism : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Recipe_RecipeSubRecipes_Inventory_IngredientDefinitions_IngredientDefinitionId",
                table: "Recipe_RecipeSubRecipes");

            migrationBuilder.DropIndex(
                name: "IX_RecipeSubRecipes_IngredientDefinitionId",
                table: "Recipe_RecipeSubRecipes");

            migrationBuilder.DropColumn(
                name: "IngredientDefinitionId",
                table: "Recipe_RecipeSubRecipes");

            migrationBuilder.DropColumn(
                name: "IsStockTracked",
                table: "Recipe_RecipeSubRecipes");

            migrationBuilder.DropColumn(
                name: "UnitCode",
                table: "Recipe_RecipeSubRecipes");

            migrationBuilder.AlterColumn<Guid>(
                name: "ProductId",
                table: "Recipe_Recipes",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.CreateIndex(
                name: "IX_Recipes_OutputIngredientDefinitionId",
                table: "Recipe_Recipes",
                column: "OutputIngredientDefinitionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Recipes_OutputIngredientDefinitionId",
                table: "Recipe_Recipes");

            migrationBuilder.AddColumn<Guid>(
                name: "IngredientDefinitionId",
                table: "Recipe_RecipeSubRecipes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsStockTracked",
                table: "Recipe_RecipeSubRecipes",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "UnitCode",
                table: "Recipe_RecipeSubRecipes",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "ProductId",
                table: "Recipe_Recipes",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_RecipeSubRecipes_IngredientDefinitionId",
                table: "Recipe_RecipeSubRecipes",
                column: "IngredientDefinitionId");

            migrationBuilder.AddForeignKey(
                name: "FK_Recipe_RecipeSubRecipes_Inventory_IngredientDefinitions_IngredientDefinitionId",
                table: "Recipe_RecipeSubRecipes",
                column: "IngredientDefinitionId",
                principalTable: "Inventory_IngredientDefinitions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
