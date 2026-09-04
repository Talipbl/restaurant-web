using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Added_ProductOrganizationUnit_And_IngredientDefinition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ================================================================
            // 1) Yeni tabloları oluştur (henüz hiçbir eski kolon/veri dokunulmadı)
            // ================================================================

            migrationBuilder.CreateTable(
                name: "Inventory_IngredientDefinitions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    BaseUnitCode = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    BaseUnitName = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    BaseUnitType = table.Column<int>(type: "int", nullable: false),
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
                    table.PrimaryKey("PK_Inventory_IngredientDefinitions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Product_ProductOrganizationUnits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrganizationUnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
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
                    table.PrimaryKey("PK_Product_ProductOrganizationUnits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Product_ProductOrganizationUnits_Product_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product_Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddColumn<Guid>(
                name: "IngredientDefinitionId",
                table: "Inventory_Ingredients",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            // ================================================================
            // 2) BACKFILL - eski veriyi yeni tablolara/kolonlara taşı (hiçbir
            // eski kolon henüz silinmedi, kaynak veri hâlâ mevcut).
            //
            // Ingredient (stok) -> IngredientDefinition (tanım) ayrımında, yeni
            // Definition satırı için MEVCUT Ingredient.Id değeri bilinçli olarak
            // yeniden kullanılıyor (iki farklı tablo olduğu için PK çakışması
            // olmaz). Bu sayede:
            //   - Ingredient.IngredientDefinitionId = Ingredient.Id (kendi kaydı)
            //   - Inventory_IngredientUnitConversions.IngredientId zaten eski
            //     Ingredient.Id'yi tuttuğu için, kolon adı IngredientDefinitionId'ye
            //     çevrildiğinde DEĞER hâlâ doğru Definition'a işaret eder - ayrı bir
            //     eşleştirme/temp tablo gerekmez.
            // ================================================================

            migrationBuilder.Sql(@"
                INSERT INTO Inventory_IngredientDefinitions
                    (Id, Name, Code, Description, BaseUnitCode, BaseUnitName, BaseUnitType, TenantId,
                     ExtraProperties, ConcurrencyStamp, CreationTime, CreatorId, LastModificationTime, LastModifierId,
                     IsDeleted, DeleterId, DeletionTime)
                SELECT
                    Id, Name, Code, Description, BaseUnitCode, BaseUnitName, BaseUnitType, TenantId,
                    ExtraProperties, ConcurrencyStamp, CreationTime, CreatorId, LastModificationTime, LastModifierId,
                    IsDeleted, DeleterId, DeletionTime
                FROM Inventory_Ingredients;

                UPDATE Inventory_Ingredients SET IngredientDefinitionId = Id;

                INSERT INTO Product_ProductOrganizationUnits
                    (Id, ProductId, OrganizationUnitId, TenantId, ExtraProperties, ConcurrencyStamp,
                     CreationTime, CreatorId, LastModificationTime, LastModifierId, IsDeleted, DeleterId, DeletionTime)
                SELECT
                    NEWID(), Id, OrganizationUnitId, TenantId, N'{}',
                    REPLACE(CONVERT(nvarchar(36), NEWID()), '-', ''),
                    GETUTCDATE(), NULL, NULL, NULL, 0, NULL, NULL
                FROM Product_Products;
            ");

            // ================================================================
            // 3) Artık güvenle eski kolonları/kısıtları kaldır
            // ================================================================

            migrationBuilder.DropForeignKey(
                name: "FK_Inventory_IngredientUnitConversions_Inventory_Ingredients_IngredientId",
                table: "Inventory_IngredientUnitConversions");

            migrationBuilder.DropIndex(
                name: "IX_Product_Products_TenantId_OrganizationUnitId",
                table: "Product_Products");

            migrationBuilder.DropIndex(
                name: "IX_Ingredients_Code",
                table: "Inventory_Ingredients");

            migrationBuilder.DropIndex(
                name: "IX_Ingredients_Name",
                table: "Inventory_Ingredients");

            migrationBuilder.DropColumn(
                name: "OrganizationUnitId",
                table: "Product_Products");

            migrationBuilder.DropColumn(
                name: "BaseUnitCode",
                table: "Inventory_Ingredients");

            migrationBuilder.DropColumn(
                name: "BaseUnitName",
                table: "Inventory_Ingredients");

            migrationBuilder.DropColumn(
                name: "BaseUnitType",
                table: "Inventory_Ingredients");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "Inventory_Ingredients");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "Inventory_Ingredients");

            migrationBuilder.DropColumn(
                name: "Name",
                table: "Inventory_Ingredients");

            migrationBuilder.RenameColumn(
                name: "IngredientId",
                table: "Inventory_IngredientUnitConversions",
                newName: "IngredientDefinitionId");

            migrationBuilder.RenameIndex(
                name: "IX_IngredientUnitConversions_IngredientId",
                table: "Inventory_IngredientUnitConversions",
                newName: "IX_IngredientUnitConversions_IngredientDefinitionId");

            // ================================================================
            // 4) Yeni index/FK'lar
            // ================================================================

            migrationBuilder.CreateIndex(
                name: "IX_Product_Products_TenantId",
                table: "Product_Products",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Ingredients_IngredientDefinitionId_OrganizationUnitId",
                table: "Inventory_Ingredients",
                columns: new[] { "IngredientDefinitionId", "OrganizationUnitId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IngredientDefinitions_Code",
                table: "Inventory_IngredientDefinitions",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IngredientDefinitions_Name",
                table: "Inventory_IngredientDefinitions",
                column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_Inventory_IngredientDefinitions_TenantId",
                table: "Inventory_IngredientDefinitions",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Product_ProductOrganizationUnits_ProductId_OrganizationUnitId",
                table: "Product_ProductOrganizationUnits",
                columns: new[] { "ProductId", "OrganizationUnitId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Product_ProductOrganizationUnits_TenantId_OrganizationUnitId",
                table: "Product_ProductOrganizationUnits",
                columns: new[] { "TenantId", "OrganizationUnitId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Inventory_Ingredients_Inventory_IngredientDefinitions_IngredientDefinitionId",
                table: "Inventory_Ingredients",
                column: "IngredientDefinitionId",
                principalTable: "Inventory_IngredientDefinitions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Inventory_IngredientUnitConversions_Inventory_IngredientDefinitions_IngredientDefinitionId",
                table: "Inventory_IngredientUnitConversions",
                column: "IngredientDefinitionId",
                principalTable: "Inventory_IngredientDefinitions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Inventory_Ingredients_Inventory_IngredientDefinitions_IngredientDefinitionId",
                table: "Inventory_Ingredients");

            migrationBuilder.DropForeignKey(
                name: "FK_Inventory_IngredientUnitConversions_Inventory_IngredientDefinitions_IngredientDefinitionId",
                table: "Inventory_IngredientUnitConversions");

            migrationBuilder.DropTable(
                name: "Inventory_IngredientDefinitions");

            migrationBuilder.DropTable(
                name: "Product_ProductOrganizationUnits");

            migrationBuilder.DropIndex(
                name: "IX_Product_Products_TenantId",
                table: "Product_Products");

            migrationBuilder.DropIndex(
                name: "IX_Ingredients_IngredientDefinitionId_OrganizationUnitId",
                table: "Inventory_Ingredients");

            migrationBuilder.DropColumn(
                name: "IngredientDefinitionId",
                table: "Inventory_Ingredients");

            migrationBuilder.RenameColumn(
                name: "IngredientDefinitionId",
                table: "Inventory_IngredientUnitConversions",
                newName: "IngredientId");

            migrationBuilder.RenameIndex(
                name: "IX_IngredientUnitConversions_IngredientDefinitionId",
                table: "Inventory_IngredientUnitConversions",
                newName: "IX_IngredientUnitConversions_IngredientId");

            migrationBuilder.AddColumn<Guid>(
                name: "OrganizationUnitId",
                table: "Product_Products",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "BaseUnitCode",
                table: "Inventory_Ingredients",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "BaseUnitName",
                table: "Inventory_Ingredients",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "BaseUnitType",
                table: "Inventory_Ingredients",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "Inventory_Ingredients",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "Inventory_Ingredients",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "Inventory_Ingredients",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_Product_Products_TenantId_OrganizationUnitId",
                table: "Product_Products",
                columns: new[] { "TenantId", "OrganizationUnitId" });

            migrationBuilder.CreateIndex(
                name: "IX_Ingredients_Code",
                table: "Inventory_Ingredients",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Ingredients_Name",
                table: "Inventory_Ingredients",
                column: "Name");

            migrationBuilder.AddForeignKey(
                name: "FK_Inventory_IngredientUnitConversions_Inventory_Ingredients_IngredientId",
                table: "Inventory_IngredientUnitConversions",
                column: "IngredientId",
                principalTable: "Inventory_Ingredients",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
