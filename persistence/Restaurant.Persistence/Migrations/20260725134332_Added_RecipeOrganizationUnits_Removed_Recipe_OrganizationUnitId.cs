using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Added_RecipeOrganizationUnits_Removed_Recipe_OrganizationUnitId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Recipe_RecipeOrganizationUnits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Recipe_RecipeOrganizationUnits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Recipe_RecipeOrganizationUnits_Recipe_Recipes_RecipeId",
                        column: x => x.RecipeId,
                        principalTable: "Recipe_Recipes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Mevcut şubeye özel reçetelerin (OrganizationUnitId <> Guid.Empty) atamasını yeni ara
            // tabloya taşı - aksi halde DropColumn sonrası bu reçeteler sessizce tenant geneline
            // dönüşür (bkz. Recipe.IsTenantWide: boş koleksiyon = tenant geneli).
            migrationBuilder.Sql(
                "INSERT INTO [Recipe_RecipeOrganizationUnits] ([Id], [OrganizationUnitId], [RecipeId]) " +
                "SELECT NEWID(), [OrganizationUnitId], [Id] FROM [Recipe_Recipes] " +
                "WHERE [OrganizationUnitId] <> '00000000-0000-0000-0000-000000000000';");

            migrationBuilder.DropIndex(
                name: "IX_Recipes_ProductId_OrganizationUnitId_IsActive",
                table: "Recipe_Recipes");

            migrationBuilder.DropColumn(
                name: "OrganizationUnitId",
                table: "Recipe_Recipes");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeOrganizationUnits_OrganizationUnitId",
                table: "Recipe_RecipeOrganizationUnits",
                column: "OrganizationUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeOrganizationUnits_RecipeId",
                table: "Recipe_RecipeOrganizationUnits",
                column: "RecipeId");

            migrationBuilder.CreateIndex(
                name: "IX_RecipeOrganizationUnits_RecipeId_OrganizationUnitId",
                table: "Recipe_RecipeOrganizationUnits",
                columns: new[] { "RecipeId", "OrganizationUnitId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Recipe_RecipeOrganizationUnits");

            migrationBuilder.AddColumn<Guid>(
                name: "OrganizationUnitId",
                table: "Recipe_Recipes",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateIndex(
                name: "IX_Recipes_ProductId_OrganizationUnitId_IsActive",
                table: "Recipe_Recipes",
                columns: new[] { "ProductId", "OrganizationUnitId", "IsActive" });
        }
    }
}
