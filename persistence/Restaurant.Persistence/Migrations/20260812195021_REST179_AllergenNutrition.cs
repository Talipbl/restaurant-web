using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST179_AllergenNutrition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "ManualAllergenTags",
                table: "Product_ProductOrganizationUnits",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "ManualCrossContaminationNote",
                table: "Product_ProductOrganizationUnits",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "AllergenTags",
                table: "Inventory_IngredientDefinitions",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<decimal>(
                name: "CaloriesPerBaseUnit",
                table: "Inventory_IngredientDefinitions",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CarbsPerBaseUnit",
                table: "Inventory_IngredientDefinitions",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "FatPerBaseUnit",
                table: "Inventory_IngredientDefinitions",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ProteinPerBaseUnit",
                table: "Inventory_IngredientDefinitions",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ManualAllergenTags",
                table: "Product_ProductOrganizationUnits");

            migrationBuilder.DropColumn(
                name: "ManualCrossContaminationNote",
                table: "Product_ProductOrganizationUnits");

            migrationBuilder.DropColumn(
                name: "AllergenTags",
                table: "Inventory_IngredientDefinitions");

            migrationBuilder.DropColumn(
                name: "CaloriesPerBaseUnit",
                table: "Inventory_IngredientDefinitions");

            migrationBuilder.DropColumn(
                name: "CarbsPerBaseUnit",
                table: "Inventory_IngredientDefinitions");

            migrationBuilder.DropColumn(
                name: "FatPerBaseUnit",
                table: "Inventory_IngredientDefinitions");

            migrationBuilder.DropColumn(
                name: "ProteinPerBaseUnit",
                table: "Inventory_IngredientDefinitions");
        }
    }
}
