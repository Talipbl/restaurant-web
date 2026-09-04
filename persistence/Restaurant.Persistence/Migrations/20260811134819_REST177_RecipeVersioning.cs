using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST177_RecipeVersioning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CurrentVersionNumber",
                table: "Recipe_Recipes",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<DateTime>(
                name: "CurrentVersionValidFrom",
                table: "Recipe_Recipes",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            // bkz. REST-177 - mevcut reçeteler için "canlı içerik ne zamandan beri geçerli" damgası,
            // reçetenin oluşturulma anıdır (henüz hiç kapanmış bir versiyonları yok).
            migrationBuilder.Sql("UPDATE [Recipe_Recipes] SET [CurrentVersionValidFrom] = [CreationTime]");

            migrationBuilder.CreateTable(
                name: "Recipe_RecipeVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    ValidFrom = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ValidTo = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PortionSize = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    PortionUnit = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    OutputIngredientDefinitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ExtraProperties = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    CreationTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LastModificationTime = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastModifierId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    DeleterId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DeletionTime = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Recipe_RecipeVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Recipe_RecipeVersions_Recipe_Recipes_RecipeId",
                        column: x => x.RecipeId,
                        principalTable: "Recipe_Recipes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Recipe_RecipeVersionItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IngredientId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    UnitCode = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RecipeVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Recipe_RecipeVersionItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Recipe_RecipeVersionItems_Inventory_IngredientDefinitions_IngredientId",
                        column: x => x.IngredientId,
                        principalTable: "Inventory_IngredientDefinitions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Recipe_RecipeVersionItems_Recipe_RecipeVersions_RecipeVersionId",
                        column: x => x.RecipeVersionId,
                        principalTable: "Recipe_RecipeVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Recipe_RecipeVersionSubRecipes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubRecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RecipeVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Recipe_RecipeVersionSubRecipes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Recipe_RecipeVersionSubRecipes_Recipe_RecipeVersions_RecipeVersionId",
                        column: x => x.RecipeVersionId,
                        principalTable: "Recipe_RecipeVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Recipe_RecipeVersionSubRecipes_Recipe_Recipes_SubRecipeId",
                        column: x => x.SubRecipeId,
                        principalTable: "Recipe_Recipes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Recipe_RecipeVersionItems_IngredientId",
                table: "Recipe_RecipeVersionItems",
                column: "IngredientId");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeVersionItems_RecipeVersionId",
                table: "Recipe_RecipeVersionItems",
                column: "RecipeVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeVersions_RecipeId",
                table: "Recipe_RecipeVersions",
                column: "RecipeId");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeVersions_RecipeId_ValidFrom_ValidTo",
                table: "Recipe_RecipeVersions",
                columns: new[] { "RecipeId", "ValidFrom", "ValidTo" });

            migrationBuilder.CreateIndex(
                name: "IX_RecipeVersions_RecipeId_VersionNumber",
                table: "Recipe_RecipeVersions",
                columns: new[] { "RecipeId", "VersionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Recipe_RecipeVersionSubRecipes_SubRecipeId",
                table: "Recipe_RecipeVersionSubRecipes",
                column: "SubRecipeId");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeVersionSubRecipes_RecipeVersionId",
                table: "Recipe_RecipeVersionSubRecipes",
                column: "RecipeVersionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Recipe_RecipeVersionItems");

            migrationBuilder.DropTable(
                name: "Recipe_RecipeVersionSubRecipes");

            migrationBuilder.DropTable(
                name: "Recipe_RecipeVersions");

            migrationBuilder.DropColumn(
                name: "CurrentVersionNumber",
                table: "Recipe_Recipes");

            migrationBuilder.DropColumn(
                name: "CurrentVersionValidFrom",
                table: "Recipe_Recipes");
        }
    }
}
