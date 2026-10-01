using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST183b_ModifierOptionBranchPricing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Product_ModifierOptions_IsActive",
                table: "Product_ModifierOptions");

            migrationBuilder.DropColumn(
                name: "ExtraCharge",
                table: "Product_ModifierOptions");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "Product_ModifierOptions");

            migrationBuilder.CreateTable(
                name: "Product_ModifierOptionOrganizationUnits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ModifierOptionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsAvailableForSale = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    ExtraCharge = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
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
                    table.PrimaryKey("PK_Product_ModifierOptionOrganizationUnits", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Product_ModifierOptionOrganizationUnits_ModifierOptionId_OrganizationUnitId",
                table: "Product_ModifierOptionOrganizationUnits",
                columns: new[] { "ModifierOptionId", "OrganizationUnitId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Product_ModifierOptionOrganizationUnits_TenantId_OrganizationUnitId",
                table: "Product_ModifierOptionOrganizationUnits",
                columns: new[] { "TenantId", "OrganizationUnitId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Product_ModifierOptionOrganizationUnits");

            migrationBuilder.AddColumn<decimal>(
                name: "ExtraCharge",
                table: "Product_ModifierOptions",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "Product_ModifierOptions",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateIndex(
                name: "IX_Product_ModifierOptions_IsActive",
                table: "Product_ModifierOptions",
                column: "IsActive");
        }
    }
}
