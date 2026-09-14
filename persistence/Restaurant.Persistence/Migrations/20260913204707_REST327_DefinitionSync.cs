using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST327_DefinitionSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Inventory_OrderLineConsumptionPlans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderLineId = table.Column<int>(type: "int", nullable: false),
                    ProductVariantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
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
                    table.PrimaryKey("PK_Inventory_OrderLineConsumptionPlans", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Sync_DefinitionSyncStates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AppliedHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    LastSyncedVersion = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastSuccessAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: true),
                    ConsecutiveFailureCount = table.Column<int>(type: "int", nullable: false),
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
                    table.PrimaryKey("PK_Sync_DefinitionSyncStates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Inventory_OrderLineConsumptionRequirements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IngredientDefinitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    UnitCode = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    OrderLineConsumptionPlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Inventory_OrderLineConsumptionRequirements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Inventory_OrderLineConsumptionRequirements_Inventory_OrderLineConsumptionPlans_OrderLineConsumptionPlanId",
                        column: x => x.OrderLineConsumptionPlanId,
                        principalTable: "Inventory_OrderLineConsumptionPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Inventory_OrderLineRecipeBindings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    OrderLineConsumptionPlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Inventory_OrderLineRecipeBindings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Inventory_OrderLineRecipeBindings_Inventory_OrderLineConsumptionPlans_OrderLineConsumptionPlanId",
                        column: x => x.OrderLineConsumptionPlanId,
                        principalTable: "Inventory_OrderLineConsumptionPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrderLineConsumptionPlans_Scope_Order_Line",
                table: "Inventory_OrderLineConsumptionPlans",
                columns: new[] { "TenantId", "OrganizationUnitId", "OrderId", "OrderLineId" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Inventory_OrderLineConsumptionRequirements_OrderLineConsumptionPlanId_IngredientDefinitionId",
                table: "Inventory_OrderLineConsumptionRequirements",
                columns: new[] { "OrderLineConsumptionPlanId", "IngredientDefinitionId" });

            migrationBuilder.CreateIndex(
                name: "IX_Inventory_OrderLineRecipeBindings_OrderLineConsumptionPlanId_RecipeId",
                table: "Inventory_OrderLineRecipeBindings",
                columns: new[] { "OrderLineConsumptionPlanId", "RecipeId" });

            migrationBuilder.CreateIndex(
                name: "IX_Sync_DefinitionSyncStates_TenantId_OrganizationUnitId",
                table: "Sync_DefinitionSyncStates",
                columns: new[] { "TenantId", "OrganizationUnitId" },
                unique: true,
                filter: "[IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Inventory_OrderLineConsumptionRequirements");

            migrationBuilder.DropTable(
                name: "Inventory_OrderLineRecipeBindings");

            migrationBuilder.DropTable(
                name: "Sync_DefinitionSyncStates");

            migrationBuilder.DropTable(
                name: "Inventory_OrderLineConsumptionPlans");
        }
    }
}
