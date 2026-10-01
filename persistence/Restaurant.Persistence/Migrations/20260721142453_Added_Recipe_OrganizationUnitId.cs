using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Added_Recipe_OrganizationUnitId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OrganizationUnitId",
                table: "Recipe_Recipes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Recipes_ProductId_OrganizationUnitId_IsActive",
                table: "Recipe_Recipes",
                columns: new[] { "ProductId", "OrganizationUnitId", "IsActive" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Recipes_ProductId_OrganizationUnitId_IsActive",
                table: "Recipe_Recipes");

            migrationBuilder.DropColumn(
                name: "OrganizationUnitId",
                table: "Recipe_Recipes");
        }
    }
}
