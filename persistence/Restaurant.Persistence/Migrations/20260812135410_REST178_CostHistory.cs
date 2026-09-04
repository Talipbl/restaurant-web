using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST178_CostHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SourceRecipeId",
                table: "Product_ProductOrganizationUnits",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SourceRecipeVersionNumber",
                table: "Product_ProductOrganizationUnits",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Inventory_IngredientCostHistories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IngredientDefinitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OldUnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    NewUnitCost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    ReferenceNumber = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    TransactionType = table.Column<int>(type: "int", nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Inventory_IngredientCostHistories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Inventory_IngredientCostHistories_Inventory_IngredientDefinitions_IngredientDefinitionId",
                        column: x => x.IngredientDefinitionId,
                        principalTable: "Inventory_IngredientDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Inventory_IngredientCostHistories_Inventory_Ingredients_IngredientId",
                        column: x => x.IngredientId,
                        principalTable: "Inventory_Ingredients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Product_ProductCostSnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Cost = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    SourceRecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SourceRecipeVersionNumber = table.Column<int>(type: "int", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Product_ProductCostSnapshots", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Product_ProductOrganizationUnits_SourceRecipeId",
                table: "Product_ProductOrganizationUnits",
                column: "SourceRecipeId");

            migrationBuilder.CreateIndex(
                name: "IX_IngredientCostHistories_IngredientId",
                table: "Inventory_IngredientCostHistories",
                column: "IngredientId");

            migrationBuilder.CreateIndex(
                name: "IX_IngredientCostHistories_OrganizationUnitId_IngredientDefinitionId_CreationTime",
                table: "Inventory_IngredientCostHistories",
                columns: new[] { "OrganizationUnitId", "IngredientDefinitionId", "CreationTime" });

            migrationBuilder.CreateIndex(
                name: "IX_Inventory_IngredientCostHistories_IngredientDefinitionId",
                table: "Inventory_IngredientCostHistories",
                column: "IngredientDefinitionId");

            migrationBuilder.CreateIndex(
                name: "IX_Product_ProductCostSnapshots_ProductId_OrganizationUnitId_CreationTime",
                table: "Product_ProductCostSnapshots",
                columns: new[] { "ProductId", "OrganizationUnitId", "CreationTime" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Inventory_IngredientCostHistories");

            migrationBuilder.DropTable(
                name: "Product_ProductCostSnapshots");

            migrationBuilder.DropIndex(
                name: "IX_Product_ProductOrganizationUnits_SourceRecipeId",
                table: "Product_ProductOrganizationUnits");

            migrationBuilder.DropColumn(
                name: "SourceRecipeId",
                table: "Product_ProductOrganizationUnits");

            migrationBuilder.DropColumn(
                name: "SourceRecipeVersionNumber",
                table: "Product_ProductOrganizationUnits");
        }
    }
}
