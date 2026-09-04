using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class REST185_Campaign : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CampaignId",
                table: "Order_OrderLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Product_Campaigns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    DiscountType = table.Column<int>(type: "int", nullable: false),
                    DiscountValue = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    StartTime = table.Column<TimeOnly>(type: "time", nullable: true),
                    EndTime = table.Column<TimeOnly>(type: "time", nullable: true),
                    ApplicableDays = table.Column<int>(type: "int", nullable: false),
                    ValidFrom = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ValidTo = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    DisplayOrder = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TenantIdForUniqueness = table.Column<Guid>(type: "uniqueidentifier", nullable: false, computedColumnSql: "COALESCE([TenantId], '00000000-0000-0000-0000-000000000000')", stored: true),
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
                    table.PrimaryKey("PK_Product_Campaigns", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Product_CampaignCategories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CampaignId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Product_CampaignCategories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Product_CampaignCategories_Product_Campaigns_CampaignId",
                        column: x => x.CampaignId,
                        principalTable: "Product_Campaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Product_CampaignMenus",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MenuId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CampaignId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Product_CampaignMenus", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Product_CampaignMenus_Product_Campaigns_CampaignId",
                        column: x => x.CampaignId,
                        principalTable: "Product_Campaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Product_CampaignOrganizationUnits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CampaignId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Product_CampaignOrganizationUnits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Product_CampaignOrganizationUnits_Product_Campaigns_CampaignId",
                        column: x => x.CampaignId,
                        principalTable: "Product_Campaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Product_CampaignProductVariants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductVariantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CampaignId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Product_CampaignProductVariants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Product_CampaignProductVariants_Product_Campaigns_CampaignId",
                        column: x => x.CampaignId,
                        principalTable: "Product_Campaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Product_CampaignSalesChannels",
                columns: table => new
                {
                    Channel = table.Column<int>(type: "int", nullable: false),
                    CampaignId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Product_CampaignSalesChannels", x => new { x.CampaignId, x.Channel });
                    table.ForeignKey(
                        name: "FK_Product_CampaignSalesChannels_Product_Campaigns_CampaignId",
                        column: x => x.CampaignId,
                        principalTable: "Product_Campaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Product_CampaignCategories_CampaignId_CategoryId",
                table: "Product_CampaignCategories",
                columns: new[] { "CampaignId", "CategoryId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Product_CampaignMenus_CampaignId_MenuId",
                table: "Product_CampaignMenus",
                columns: new[] { "CampaignId", "MenuId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Product_CampaignOrganizationUnits_CampaignId_OrganizationUnitId",
                table: "Product_CampaignOrganizationUnits",
                columns: new[] { "CampaignId", "OrganizationUnitId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Product_CampaignProductVariants_CampaignId_ProductVariantId",
                table: "Product_CampaignProductVariants",
                columns: new[] { "CampaignId", "ProductVariantId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Product_Campaigns_IsActive",
                table: "Product_Campaigns",
                column: "IsActive");

            migrationBuilder.CreateIndex(
                name: "IX_Product_Campaigns_TenantId",
                table: "Product_Campaigns",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Product_Campaigns_TenantId_Code",
                table: "Product_Campaigns",
                columns: new[] { "TenantIdForUniqueness", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Product_CampaignCategories");

            migrationBuilder.DropTable(
                name: "Product_CampaignMenus");

            migrationBuilder.DropTable(
                name: "Product_CampaignOrganizationUnits");

            migrationBuilder.DropTable(
                name: "Product_CampaignProductVariants");

            migrationBuilder.DropTable(
                name: "Product_CampaignSalesChannels");

            migrationBuilder.DropTable(
                name: "Product_Campaigns");

            migrationBuilder.DropColumn(
                name: "CampaignId",
                table: "Order_OrderLines");
        }
    }
}
