using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Restaurant.Persistence.Migrations
{
    /// <summary>
    /// bkz. REST-203 - Product'ı satılabilir birimden (Price/Unit/StockMode) şemsiye kataloğa
    /// indirger; bu alanlar yeni ProductVariant entity'sine taşınıyor. Bu bir GERÇEK veri
    /// migration'ı (bu repo'daki önceki migration'ların çoğu additive/backfill'siz oldu) - mevcut
    /// her Product için IsDefault=true bir ProductVariant açılır ve ProductOrganizationUnit/
    /// Recipe/OrderLine/ProductCostSnapshot'ın eski Product.Id referansları o varsayılan varyantın
    /// (YENİ üretilen) Id'sine yeniden bağlanır - basit bir kolon RENAME'i YETERLİ DEĞİL, çünkü
    /// hedef satırların kimlikleri (ProductVariant.Id) Product.Id'den FARKLIDIR.
    /// </summary>
    public partial class REST203_ProductVariant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ================================================================
            // 1) Yeni ProductVariant tablosunu oluştur (henüz hiçbir eski kolon/veri dokunulmadı)
            // ================================================================

            migrationBuilder.DropForeignKey(
                name: "FK_Product_ProductOrganizationUnits_Product_Products_ProductId",
                table: "Product_ProductOrganizationUnits");

            migrationBuilder.CreateTable(
                name: "Product_ProductVariants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Code = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Price = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false, defaultValue: "TRY"),
                    Unit = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false, defaultValue: "pcs"),
                    StockMode = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    StockIngredientDefinitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    StockQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: true),
                    StockUnitCode = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    DisplayOrder = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    IsDefault = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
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
                    table.PrimaryKey("PK_Product_ProductVariants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Product_ProductVariants_Product_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Product_Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Product_ProductVariants_IsActive",
                table: "Product_ProductVariants",
                column: "IsActive");

            migrationBuilder.CreateIndex(
                name: "IX_Product_ProductVariants_ProductId",
                table: "Product_ProductVariants",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_Product_ProductVariants_TenantId",
                table: "Product_ProductVariants",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Product_ProductVariants_TenantId_Code",
                table: "Product_ProductVariants",
                columns: new[] { "TenantIdForUniqueness", "Code" },
                unique: true,
                filter: "[IsDeleted] = 0");

            // ================================================================
            // 2) BACKFILL - her Product için IsDefault=true bir ProductVariant aç, eski
            // Price/Currency/Unit/StockMode+link alanlarını oraya taşı. Product.Code'u
            // varsayılan varyantın Code'u olarak yeniden kullanıyoruz (iki alan FARKLI unique
            // index kapsamında olduğundan çakışma yok). Denetim (audit) alanları Product'tan
            // AYNEN kopyalanıyor - bu satırlar kavramsal olarak "yeni" değil, var olan verinin
            // bölünmüş hali.
            // ================================================================

            migrationBuilder.Sql(@"
                INSERT INTO Product_ProductVariants
                    (Id, ProductId, Name, Code, Price, Currency, Unit, StockMode, StockIngredientDefinitionId,
                     StockQuantity, StockUnitCode, IsActive, DisplayOrder, IsDefault, TenantId,
                     ExtraProperties, ConcurrencyStamp, CreationTime, CreatorId, LastModificationTime, LastModifierId,
                     IsDeleted, DeleterId, DeletionTime)
                SELECT
                    NEWID(), Id, NULL, Code, Price, Currency, Unit, StockMode, StockIngredientDefinitionId,
                    StockQuantity, StockUnitCode, IsActive, DisplayOrder, 1, TenantId,
                    N'{}', REPLACE(CONVERT(nvarchar(36), NEWID()), '-', ''), CreationTime, CreatorId, LastModificationTime, LastModifierId,
                    IsDeleted, DeleterId, DeletionTime
                FROM Product_Products;
            ");

            // ================================================================
            // 3) Bağımlı tablolar: eski ProductId(-benzeri) kolonlarını, yeni açılan varsayılan
            // varyantın Id'sine göre backfill edilmiş ProductVariantId kolonlarıyla değiştir.
            // Basit bir RENAME YETERSİZ - hedef artık Product.Id değil, YENİ üretilen
            // ProductVariant.Id.
            // ================================================================

            // -- Product_ProductOrganizationUnits (zorunlu) --
            migrationBuilder.AddColumn<Guid>(
                name: "ProductVariantId",
                table: "Product_ProductOrganizationUnits",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.Sql(@"
                UPDATE poU
                SET poU.ProductVariantId = pv.Id
                FROM Product_ProductOrganizationUnits poU
                INNER JOIN Product_ProductVariants pv ON pv.ProductId = poU.ProductId AND pv.IsDefault = 1;
            ");

            migrationBuilder.DropIndex(
                name: "IX_Product_ProductOrganizationUnits_ProductId_OrganizationUnitId",
                table: "Product_ProductOrganizationUnits");

            migrationBuilder.DropColumn(
                name: "ProductId",
                table: "Product_ProductOrganizationUnits");

            migrationBuilder.AlterColumn<Guid>(
                name: "ProductVariantId",
                table: "Product_ProductOrganizationUnits",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Product_ProductOrganizationUnits_ProductVariantId_OrganizationUnitId",
                table: "Product_ProductOrganizationUnits",
                columns: new[] { "ProductVariantId", "OrganizationUnitId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Product_ProductOrganizationUnits_Product_ProductVariants_ProductVariantId",
                table: "Product_ProductOrganizationUnits",
                column: "ProductVariantId",
                principalTable: "Product_ProductVariants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            // -- Recipe_Recipes (opsiyonel - yalnızca dolu olan satırlar backfill edilir) --
            migrationBuilder.AddColumn<Guid>(
                name: "OutputProductVariantId",
                table: "Recipe_Recipes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.Sql(@"
                UPDATE r
                SET r.OutputProductVariantId = pv.Id
                FROM Recipe_Recipes r
                INNER JOIN Product_ProductVariants pv ON pv.ProductId = r.ProductId AND pv.IsDefault = 1
                WHERE r.ProductId IS NOT NULL;
            ");

            migrationBuilder.DropIndex(
                name: "IX_Recipes_ProductId_IsActive",
                table: "Recipe_Recipes");

            migrationBuilder.DropIndex(
                name: "IX_Recipes_ProductId",
                table: "Recipe_Recipes");

            migrationBuilder.DropColumn(
                name: "ProductId",
                table: "Recipe_Recipes");

            migrationBuilder.CreateIndex(
                name: "IX_Recipes_ProductVariantId",
                table: "Recipe_Recipes",
                column: "OutputProductVariantId");

            migrationBuilder.CreateIndex(
                name: "IX_Recipes_ProductVariantId_IsActive",
                table: "Recipe_Recipes",
                columns: new[] { "OutputProductVariantId", "IsActive" });

            // -- Order_OrderLines (zorunlu) --
            migrationBuilder.AddColumn<Guid>(
                name: "ProductVariantId",
                table: "Order_OrderLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.Sql(@"
                UPDATE ol
                SET ol.ProductVariantId = pv.Id
                FROM Order_OrderLines ol
                INNER JOIN Product_ProductVariants pv ON pv.ProductId = ol.ProductId AND pv.IsDefault = 1;
            ");

            migrationBuilder.DropIndex(
                name: "IX_OrderLines_ProductId",
                table: "Order_OrderLines");

            migrationBuilder.DropColumn(
                name: "ProductId",
                table: "Order_OrderLines");

            migrationBuilder.AlterColumn<Guid>(
                name: "ProductVariantId",
                table: "Order_OrderLines",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderLines_ProductVariantId",
                table: "Order_OrderLines",
                column: "ProductVariantId");

            // -- Product_ProductCostSnapshots (zorunlu) --
            migrationBuilder.AddColumn<Guid>(
                name: "ProductVariantId",
                table: "Product_ProductCostSnapshots",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.Sql(@"
                UPDATE s
                SET s.ProductVariantId = pv.Id
                FROM Product_ProductCostSnapshots s
                INNER JOIN Product_ProductVariants pv ON pv.ProductId = s.ProductId AND pv.IsDefault = 1;
            ");

            migrationBuilder.DropIndex(
                name: "IX_Product_ProductCostSnapshots_ProductId_OrganizationUnitId_CreationTime",
                table: "Product_ProductCostSnapshots");

            migrationBuilder.DropColumn(
                name: "ProductId",
                table: "Product_ProductCostSnapshots");

            migrationBuilder.AlterColumn<Guid>(
                name: "ProductVariantId",
                table: "Product_ProductCostSnapshots",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Product_ProductCostSnapshots_ProductVariantId_OrganizationUnitId_CreationTime",
                table: "Product_ProductCostSnapshots",
                columns: new[] { "ProductVariantId", "OrganizationUnitId", "CreationTime" });

            // ================================================================
            // 4) Artık güvenle Product_Products'tan taşınan eski kolonları kaldır (backfill'den SONRA)
            // ================================================================

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "Product_Products");

            migrationBuilder.DropColumn(
                name: "Price",
                table: "Product_Products");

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

            migrationBuilder.DropColumn(
                name: "Unit",
                table: "Product_Products");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // ================================================================
            // 1) Product_Products'a eski kolonları geri ekle, varsayılan varyanttan backfill et
            // ================================================================

            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "Product_Products",
                type: "nvarchar(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "TRY");

            migrationBuilder.AddColumn<decimal>(
                name: "Price",
                table: "Product_Products",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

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

            migrationBuilder.AddColumn<string>(
                name: "Unit",
                table: "Product_Products",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "pcs");

            migrationBuilder.Sql(@"
                UPDATE p
                SET p.Price = pv.Price, p.Currency = pv.Currency, p.Unit = pv.Unit, p.StockMode = pv.StockMode,
                    p.StockIngredientDefinitionId = pv.StockIngredientDefinitionId, p.StockQuantity = pv.StockQuantity,
                    p.StockUnitCode = pv.StockUnitCode
                FROM Product_Products p
                INNER JOIN Product_ProductVariants pv ON pv.ProductId = p.Id AND pv.IsDefault = 1;
            ");

            // ================================================================
            // 2) Bağımlı tablolarda eski ProductId(-benzeri) kolonlarını geri aç, ProductVariantId
            // üzerinden (varyantın sahibi Product'ına) backfill et, sonra ProductVariantId'yi kaldır
            // ================================================================

            migrationBuilder.DropForeignKey(
                name: "FK_Product_ProductOrganizationUnits_Product_ProductVariants_ProductVariantId",
                table: "Product_ProductOrganizationUnits");

            // -- Product_ProductOrganizationUnits --
            migrationBuilder.AddColumn<Guid>(
                name: "ProductId",
                table: "Product_ProductOrganizationUnits",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.Sql(@"
                UPDATE poU
                SET poU.ProductId = pv.ProductId
                FROM Product_ProductOrganizationUnits poU
                INNER JOIN Product_ProductVariants pv ON pv.Id = poU.ProductVariantId;
            ");

            migrationBuilder.DropIndex(
                name: "IX_Product_ProductOrganizationUnits_ProductVariantId_OrganizationUnitId",
                table: "Product_ProductOrganizationUnits");

            migrationBuilder.DropColumn(
                name: "ProductVariantId",
                table: "Product_ProductOrganizationUnits");

            migrationBuilder.AlterColumn<Guid>(
                name: "ProductId",
                table: "Product_ProductOrganizationUnits",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Product_ProductOrganizationUnits_ProductId_OrganizationUnitId",
                table: "Product_ProductOrganizationUnits",
                columns: new[] { "ProductId", "OrganizationUnitId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Product_ProductOrganizationUnits_Product_Products_ProductId",
                table: "Product_ProductOrganizationUnits",
                column: "ProductId",
                principalTable: "Product_Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            // -- Recipe_Recipes --
            migrationBuilder.AddColumn<Guid>(
                name: "ProductId",
                table: "Recipe_Recipes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.Sql(@"
                UPDATE r
                SET r.ProductId = pv.ProductId
                FROM Recipe_Recipes r
                INNER JOIN Product_ProductVariants pv ON pv.Id = r.OutputProductVariantId
                WHERE r.OutputProductVariantId IS NOT NULL;
            ");

            migrationBuilder.DropIndex(
                name: "IX_Recipes_ProductVariantId_IsActive",
                table: "Recipe_Recipes");

            migrationBuilder.DropIndex(
                name: "IX_Recipes_ProductVariantId",
                table: "Recipe_Recipes");

            migrationBuilder.DropColumn(
                name: "OutputProductVariantId",
                table: "Recipe_Recipes");

            migrationBuilder.CreateIndex(
                name: "IX_Recipes_ProductId",
                table: "Recipe_Recipes",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_Recipes_ProductId_IsActive",
                table: "Recipe_Recipes",
                columns: new[] { "ProductId", "IsActive" });

            // -- Order_OrderLines --
            migrationBuilder.AddColumn<Guid>(
                name: "ProductId",
                table: "Order_OrderLines",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.Sql(@"
                UPDATE ol
                SET ol.ProductId = pv.ProductId
                FROM Order_OrderLines ol
                INNER JOIN Product_ProductVariants pv ON pv.Id = ol.ProductVariantId;
            ");

            migrationBuilder.DropIndex(
                name: "IX_OrderLines_ProductVariantId",
                table: "Order_OrderLines");

            migrationBuilder.DropColumn(
                name: "ProductVariantId",
                table: "Order_OrderLines");

            migrationBuilder.AlterColumn<Guid>(
                name: "ProductId",
                table: "Order_OrderLines",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderLines_ProductId",
                table: "Order_OrderLines",
                column: "ProductId");

            // -- Product_ProductCostSnapshots --
            migrationBuilder.AddColumn<Guid>(
                name: "ProductId",
                table: "Product_ProductCostSnapshots",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.Sql(@"
                UPDATE s
                SET s.ProductId = pv.ProductId
                FROM Product_ProductCostSnapshots s
                INNER JOIN Product_ProductVariants pv ON pv.Id = s.ProductVariantId;
            ");

            migrationBuilder.DropIndex(
                name: "IX_Product_ProductCostSnapshots_ProductVariantId_OrganizationUnitId_CreationTime",
                table: "Product_ProductCostSnapshots");

            migrationBuilder.DropColumn(
                name: "ProductVariantId",
                table: "Product_ProductCostSnapshots");

            migrationBuilder.AlterColumn<Guid>(
                name: "ProductId",
                table: "Product_ProductCostSnapshots",
                type: "uniqueidentifier",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Product_ProductCostSnapshots_ProductId_OrganizationUnitId_CreationTime",
                table: "Product_ProductCostSnapshots",
                columns: new[] { "ProductId", "OrganizationUnitId", "CreationTime" });

            // ================================================================
            // 3) Yeni ProductVariant tablosunu kaldır
            // ================================================================

            migrationBuilder.DropTable(
                name: "Product_ProductVariants");
        }
    }
}
