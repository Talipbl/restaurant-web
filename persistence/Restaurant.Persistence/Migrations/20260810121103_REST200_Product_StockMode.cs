using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST200_Product_StockMode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "StockIngredientDefinitionId",
                table: "Product_Products",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StockMode",
                table: "Product_Products",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "StockQuantity",
                table: "Product_Products",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StockUnitCode",
                table: "Product_Products",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "StockIngredientDefinitionId",
                table: "Product_Products");

            migrationBuilder.DropColumn(
                name: "StockMode",
                table: "Product_Products");

            migrationBuilder.DropColumn(
                name: "StockQuantity",
                table: "Product_Products");

            migrationBuilder.DropColumn(
                name: "StockUnitCode",
                table: "Product_Products");
        }
    }
}
