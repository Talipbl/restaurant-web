using Microsoft.EntityFrameworkCore;
using Restaurant.Inventory;
using Restaurant.Products.Constants;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using System;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Restaurant.Products.EntityFrameworkCore;

public static class ProductDbContextModelCreatingExtensions
{
    public static void ConfigureProduct(
        this ModelBuilder builder)
    {
        Check.NotNull(builder, nameof(builder));

        builder.Entity<Product>(b =>
        {
            //Configure table & schema name
            b.ToTable(ProductDbProperties.DbTablePrefix + "Products", ProductDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.Name)
                .IsRequired()
                .HasMaxLength(ProductConsts.MaxNameLength);

            b.Property(x => x.Code)
                .IsRequired()
                .HasMaxLength(ProductConsts.MaxCodeLength);

            b.Property(x => x.Description)
                .HasMaxLength(ProductConsts.MaxDescriptionLength);

            b.Property(x => x.CategoryId)
                .IsRequired();

            b.Property(x => x.ImageUrl)
                .HasMaxLength(500)
                .IsRequired(false);

            b.Property(x => x.IsAvailableInMenu)
                .HasDefaultValue(true);

            b.Property(x => x.IsActive)
                .HasDefaultValue(true);

            b.Property(x => x.DisplayOrder)
                .HasDefaultValue(0);

            // bkz. REST-181
            b.Property(x => x.TaxRate)
                .HasPrecision(5, 2)
                .IsRequired(false);

            /* ========================================
             * RELATIONSHIPS
             * ======================================== */

            // Product -> ProductCategory (many-to-one)
            b.HasOne<ProductCategory>()
                .WithMany()
                .HasForeignKey(x => x.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);

            // bkz. REST-203: Product -> ProductVariant (one-to-many). Bu ilişki YALNIZCA burada
            // tanımlanmalı - ProductVariant tarafında aynı ProductId FK'sı için ikinci bir
            // HasOne/HasMany çağrısı yapılırsa (isimsiz WithMany() ile), EF Core bunu farklı bir
            // ilişki sanıp ikinci, kullanılmayan bir "shadow" FK kolonu (ör. "ProductId1") üretir;
            // Variants.Any(...) sorguları da o hayalet kolonu kullanıp hep boş sonuç döner (bkz.
            // geçmiş migration hatası - ProductOrganizationUnit'te aynı desen).
            b.HasMany(x => x.Variants)
                .WithOne()
                .HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Cascade);

            /* ========================================
             * INDEXES
             * ======================================== */
            b.HasIndex(x => x.TenantId);

            // Code, tenant sınırları içinde benzersiz olmalı; soft-delete edilmiş kayıtlar hariçtir.
            b.HasIndex(x => new { x.TenantId, x.Code })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Products_TenantId_Code");

            b.HasIndex(x => x.Name)
                .HasDatabaseName("IX_Products_Name");

            b.HasIndex(x => x.CategoryId)
                .HasDatabaseName("IX_Products_CategoryId");

            b.HasIndex(x => x.IsActive)
                .HasDatabaseName("IX_Products_IsActive");

            b.HasIndex(x => x.IsAvailableInMenu)
                .HasDatabaseName("IX_Products_IsAvailableInMenu");

            // Composite: CategoryId + IsActive + DisplayOrder (menü sorgulama için)
            b.HasIndex(x => new { x.CategoryId, x.IsActive, x.DisplayOrder })
                .HasDatabaseName("IX_Products_CategoryId_IsActive_DisplayOrder");

            //b.HasQueryFilter(x => !x.IsDeleted);
        });

        builder.Entity<ProductVariant>(b =>
        {
            //Configure table & schema name
            b.ToTable(ProductDbProperties.DbTablePrefix + "ProductVariants", ProductDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.ProductId)
                .IsRequired();

            b.Property(x => x.Name)
                .HasMaxLength(ProductConsts.MaxNameLength)
                .IsRequired(false);

            b.Property(x => x.Code)
                .IsRequired()
                .HasMaxLength(ProductConsts.MaxCodeLength);

            b.Property(x => x.Price)
                .HasPrecision(18, 2)
                .IsRequired();

            b.Property(x => x.Currency)
                .IsRequired()
                .HasMaxLength(3)
                .HasDefaultValue("TRY");

            b.Property(x => x.Unit)
                .IsRequired()
                .HasMaxLength(ProductConsts.MaxUnitLength)
                .HasDefaultValue("pcs");

            // bkz. REST-200/203: satıldığında ne düşeceği. StockIngredientDefinitionId'ye
            // BİLEREK FK kurulmuyor - Inventory.IngredientDefinition, Product'ın kendi
            // DbContext'inde konfigüre edilmiyor; cross-module referans bütünlüğü Application
            // katmanında sağlanıyor (bkz. RecipeSubRecipe/Recipe.OutputIngredientDefinitionId).
            b.Property(x => x.StockMode)
                .HasConversion<int>()
                .HasDefaultValue(ProductStockMode.Recipe);

            b.Property(x => x.StockIngredientDefinitionId)
                .IsRequired(false);

            b.Property(x => x.StockQuantity)
                .HasPrecision(18, 4)
                .IsRequired(false);

            b.Property(x => x.StockUnitCode)
                .HasMaxLength(10)
                .IsRequired(false);

            b.Property(x => x.IsActive)
                .HasDefaultValue(true);

            b.Property(x => x.DisplayOrder)
                .HasDefaultValue(0);

            b.Property(x => x.IsDefault)
                .HasDefaultValue(false);

            // bkz. REST-218
            b.Property(x => x.DepartmentId)
                .IsRequired(false);

            /* ========================================
             * RELATIONSHIPS
             * ======================================== */

            // bkz. REST-203: ProductVariant -> ProductOrganizationUnit (one-to-many). Bu ilişki
            // YALNIZCA burada tanımlanmalı (bkz. Product -> Variants üstündeki AYNI shadow-FK
            // uyarısı) - ProductOrganizationUnit tarafında ikinci bir HasOne/HasMany EKLENMEMELİ.
            b.HasMany(x => x.ProductOrganizationUnits)
                .WithOne()
                .HasForeignKey(x => x.ProductVariantId)
                .OnDelete(DeleteBehavior.Cascade);

            // bkz. REST-218 - Product -> ProductCategory İLE AYNI desen (gerçek FK + Restrict);
            // uygulama katmanındaki DepartmentAppService.DeleteAsync guard'ı bunu kullanıcıya temiz
            // bir BusinessException olarak önceden gösterir, bu FK yalnızca son çare bütünlük ağıdır.
            b.HasOne<Department>()
                .WithMany()
                .HasForeignKey(x => x.DepartmentId)
                .OnDelete(DeleteBehavior.Restrict);

            /* ========================================
             * INDEXES
             * ======================================== */
            b.HasIndex(x => x.TenantId);

            b.HasIndex(x => x.ProductId)
                .HasDatabaseName("IX_Product_ProductVariants_ProductId");

            // Code, tenant sınırları içinde benzersiz olmalı - Product.Code ile AYNI desen, ama
            // KENDİ index kapsamında (iki tablo farklı unique index'ler, aynı değer çakışmaz).
            b.HasIndex(x => new { x.TenantId, x.Code })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Product_ProductVariants_TenantId_Code");

            b.HasIndex(x => x.IsActive)
                .HasDatabaseName("IX_Product_ProductVariants_IsActive");

            b.HasIndex(x => x.DepartmentId)
                .HasDatabaseName("IX_Product_ProductVariants_DepartmentId");
        });

        builder.Entity<ProductOrganizationUnit>(b =>
        {
            //Configure table & schema name
            b.ToTable(ProductDbProperties.DbTablePrefix + "ProductOrganizationUnits", ProductDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            b.Property(x => x.ProductVariantId)
                .IsRequired();

            b.Property(x => x.IsAvailableForSale)
                .HasDefaultValue(false);

            b.Property(x => x.Cost)
                .HasPrecision(18, 4)
                .IsRequired(false);

            b.Property(x => x.Currency)
                .HasMaxLength(3)
                .IsRequired(false);

            // bkz. REST-178 - maliyet kaynağı izleme. FK YOK (Product modülü Recipe modülüne
            // bağımlı değil).
            b.Property(x => x.SourceRecipeId)
                .IsRequired(false);

            b.Property(x => x.SourceRecipeVersionNumber)
                .IsRequired(false);

            // bkz. REST-179 - elle eklenen alerjen/çapraz bulaşma uyarısı (şubeye özel).
            b.Property(x => x.ManualAllergenTags)
                .HasDefaultValue(AllergenType.None);

            b.Property(x => x.ManualCrossContaminationNote)
                .HasMaxLength(500);

            // ProductVariant -> ProductOrganizationUnit ilişkisi ProductVariant entity'sinin
            // konfigürasyonunda (HasMany(x => x.ProductOrganizationUnits)) tanımlanıyor; burada
            // tekrar tanımlanırsa EF Core aynı ProductVariantId FK'sı için ikinci, adsız bir
            // ilişki daha oluşturuyor (shadow "ProductVariantId1" kolonu - bkz. geçmiş migration
            // hatası).

            /* ========================================
             * INDEXES
             * ======================================== */

            // Aynı varyant aynı şubede yalnızca bir kez açık olabilir
            b.HasIndex(x => new { x.ProductVariantId, x.OrganizationUnitId })
                .IsUnique()
                .HasDatabaseName("IX_Product_ProductOrganizationUnits_ProductVariantId_OrganizationUnitId");

            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId })
                .HasDatabaseName("IX_Product_ProductOrganizationUnits_TenantId_OrganizationUnitId");

            // bkz. REST-178 - bir reçete silinirken kaynak olduğu TÜM satırları bulmak için
            // (ClearProductCostBySourceRecipeIdAsync).
            b.HasIndex(x => x.SourceRecipeId)
                .HasDatabaseName("IX_Product_ProductOrganizationUnits_SourceRecipeId");
        });

        builder.Entity<ProductVariantPrice>(b =>
        {
            //Configure table & schema name
            b.ToTable(ProductDbProperties.DbTablePrefix + "ProductVariantPrices", ProductDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.ProductVariantId)
                .IsRequired();

            b.Property(x => x.OrganizationUnitId)
                .IsRequired();

            // bkz. REST-180 - null = bu şube+varyant için TÜM kanallar geçerli varsayılan.
            b.Property(x => x.SalesChannel)
                .HasConversion<int?>()
                .IsRequired(false);

            b.Property(x => x.Price)
                .HasPrecision(18, 4)
                .IsRequired();

            /* ========================================
             * INDEXES
             * ======================================== */

            // bkz. REST-180 - SalesChannel nullable olduğundan SQL Server'ın "NULL != NULL"
            // davranışı aynı varyant+şube için birden fazla "kanaldan bağımsız" (SalesChannel=null)
            // satıra izin verirdi - Product/ProductCategory.Code'daki AYNI COALESCE deseni, gerçek
            // enum değerleriyle (1'den başlıyor) ÇAKIŞMAYAN bir sentinel (0) ile uygulanıyor.
            // TenantId'ye AYRICA gerek yok - ProductVariantId/OrganizationUnitId zaten GUID
            // referanslar olduğundan (ProductOrganizationUnit'in kendi unique index'i ile AYNI
            // gerekçe) tenant'lar arası çakışma riski yok.
            b.Property<int>("SalesChannelForUniqueness")
                .HasComputedColumnSql("COALESCE([SalesChannel], 0)", stored: true);

            b.HasIndex(nameof(ProductVariantPrice.ProductVariantId), nameof(ProductVariantPrice.OrganizationUnitId), "SalesChannelForUniqueness")
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Product_ProductVariantPrices_Variant_OU_Channel");

            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId })
                .HasDatabaseName("IX_Product_ProductVariantPrices_TenantId_OrganizationUnitId");
        });

        builder.Entity<ProductBarcode>(b =>
        {
            //Configure table & schema name
            b.ToTable(ProductDbProperties.DbTablePrefix + "ProductBarcodes", ProductDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.ProductVariantId)
                .IsRequired();

            b.Property(x => x.Value)
                .IsRequired()
                .HasMaxLength(ProductBarcodeConsts.MaxValueLength);

            b.Property(x => x.NormalizedValue)
                .IsRequired()
                .HasMaxLength(ProductBarcodeConsts.MaxValueLength);

            b.Property(x => x.Type)
                .HasConversion<int>()
                .IsRequired();

            b.Property(x => x.UnitMultiplier)
                .HasPrecision(18, 4)
                .IsRequired();

            /* ========================================
             * INDEXES
             * ======================================== */

            b.HasIndex(x => x.ProductVariantId)
                .HasDatabaseName("IX_Product_ProductBarcodes_ProductVariantId");

            // Aynı barkod bir kiracıda yalnızca BİR aktif varyanta bağlı olabilir; başka kiracı
            // aynı değeri serbestçe kullanır (TenantId index'in parçası). Filtre IsActive'i de
            // içerir - pasifleştirilmiş bir barkodun değeri yeniden kullanılabilir olmalı.
            // Karşılaştırma normalize edilmiş kolon üzerindedir: normalizasyon UYGULAMADA yapılır
            // (bkz. ProductBarcode.Normalize), SQL UPPER()'a bırakılmaz - Türkçe collation'da
            // UPPER('i') → 'İ' üretip .NET tarafıyla uyuşmazdı.
            b.HasIndex(x => new { x.TenantId, x.NormalizedValue })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0 AND [IsActive] = 1")
                .HasDatabaseName("IX_Product_ProductBarcodes_TenantId_NormalizedValue");
        });

        builder.Entity<ProductCostSnapshot>(b =>
        {
            //Configure table & schema name
            b.ToTable(ProductDbProperties.DbTablePrefix + "ProductCostSnapshots", ProductDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            b.Property(x => x.ProductVariantId)
                .IsRequired();

            b.Property(x => x.Cost)
                .HasPrecision(18, 4)
                .IsRequired();

            b.Property(x => x.Currency)
                .HasMaxLength(3)
                .IsRequired();

            b.Property(x => x.SourceRecipeId)
                .IsRequired();

            b.Property(x => x.SourceRecipeVersionNumber)
                .IsRequired();

            /* ========================================
             * INDEXES
             * ======================================== */

            // Bir varyantın bir şubedeki maliyet trendi için (tarihe göre - CreationTime)
            b.HasIndex(x => new { x.ProductVariantId, x.OrganizationUnitId, x.CreationTime })
                .HasDatabaseName("IX_Product_ProductCostSnapshots_ProductVariantId_OrganizationUnitId_CreationTime");
        });

        builder.Entity<ProductCategory>(b =>
        {
            //Configure table & schema name
            b.ToTable(ProductDbProperties.DbTablePrefix + "ProductCategories", ProductDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.Name)
                .IsRequired()
                .HasMaxLength(ProductCategoryConsts.MaxNameLength);

            b.Property(x => x.Code)
                .IsRequired()
                .HasMaxLength(ProductCategoryConsts.MaxCodeLength);

            b.Property(x => x.Description)
                .HasMaxLength(ProductCategoryConsts.MaxDescriptionLength);

            b.Property(x => x.ParentCategoryId)
                .IsRequired(false);

            b.Property(x => x.IconUrl)
                .HasMaxLength(500)
                .IsRequired(false);

            b.Property(x => x.ColorCode)
                .HasMaxLength(20)
                .IsRequired(false);

            b.Property(x => x.IsActive)
                .HasDefaultValue(true);

            b.Property(x => x.DisplayOrder)
                .HasDefaultValue(0);

            // bkz. REST-181
            b.Property(x => x.TaxRate)
                .HasPrecision(5, 2)
                .IsRequired(false);

            /* ========================================
             * RELATIONSHIPS (Self-reference)
             * ======================================== */

            // ProductCategory -> ParentCategory (self-reference)
            b.HasOne<ProductCategory>()
                .WithMany()
                .HasForeignKey(x => x.ParentCategoryId)
                .OnDelete(DeleteBehavior.Restrict);

            /* ========================================
             * INDEXES
             * ======================================== */
            b.HasIndex(x => x.TenantId);

            // Code tenant sınırları içinde, host (TenantId=null) kayıtları dahil benzersizdir.
            b.HasIndex(x => new { x.TenantId, x.Code })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_ProductCategories_TenantId_Code");

            b.HasIndex(x => x.Name)
                .HasDatabaseName("IX_ProductCategories_Name");

            b.HasIndex(x => x.ParentCategoryId)
                .HasDatabaseName("IX_ProductCategories_ParentCategoryId");

            b.HasIndex(x => x.IsActive)
                .HasDatabaseName("IX_ProductCategories_IsActive");

            b.HasIndex(x => new { x.IsActive, x.DisplayOrder })
                .HasDatabaseName("IX_ProductCategories_IsActive_DisplayOrder");

            //b.HasQueryFilter(x => !x.IsDeleted);
        });

        /* ========================================
         * DEPARTMENT (bkz. REST-218 - gelir merkezi, ProductOrganizationUnit İLE AYNI branch-
         * scoping deseni - OrganizationUnitFilteredDbContext bu entity'yi IMultiOrganizationUnit
         * üzerinden otomatik filtreler)
         * ======================================== */
        builder.Entity<Department>(b =>
        {
            b.ToTable(ProductDbProperties.DbTablePrefix + "Departments", ProductDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            b.Property(x => x.Name)
                .IsRequired()
                .HasMaxLength(DepartmentConsts.MaxNameLength);

            b.Property(x => x.IsActive)
                .HasDefaultValue(true);

            b.Property(x => x.DisplayOrder)
                .HasDefaultValue(0);

            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId })
                .HasDatabaseName("IX_Product_Departments_TenantId_OrganizationUnitId");

            b.HasIndex(x => new { x.OrganizationUnitId, x.IsActive, x.DisplayOrder })
                .HasDatabaseName("IX_Product_Departments_OrganizationUnitId_IsActive_DisplayOrder");
        });

        builder.Entity<ModifierGroup>(b =>
        {
            //Configure table & schema name
            b.ToTable(ProductDbProperties.DbTablePrefix + "ModifierGroups", ProductDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.Name)
                .IsRequired()
                .HasMaxLength(ModifierGroupConsts.MaxNameLength);

            b.Property(x => x.Code)
                .IsRequired()
                .HasMaxLength(ModifierGroupConsts.MaxCodeLength);

            b.Property(x => x.IsRequired)
                .HasDefaultValue(false);

            b.Property(x => x.SelectionType)
                .HasConversion<int>();

            b.Property(x => x.DisplayOrder)
                .HasDefaultValue(0);

            b.Property(x => x.IsActive)
                .HasDefaultValue(true);

            /* ========================================
             * INDEXES
             * ======================================== */
            b.HasIndex(x => x.TenantId);

            b.HasIndex(x => new { x.TenantId, x.Code })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Product_ModifierGroups_TenantId_Code");

            b.HasIndex(x => x.IsActive)
                .HasDatabaseName("IX_Product_ModifierGroups_IsActive");
        });

        builder.Entity<ModifierOption>(b =>
        {
            //Configure table & schema name
            b.ToTable(ProductDbProperties.DbTablePrefix + "ModifierOptions", ProductDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.ModifierGroupId)
                .IsRequired();

            b.Property(x => x.Name)
                .IsRequired()
                .HasMaxLength(ModifierOptionConsts.MaxNameLength);

            b.Property(x => x.DisplayOrder)
                .HasDefaultValue(0);

            /* ========================================
             * OWNED COLLECTION (tek seviye - ModifierOption zaten BAĞIMSIZ bir aggregate, bkz.
             * sınıf üstü açıklama)
             * ======================================== */

            // ModifierIngredientDelta'nın kendi Id'si YOK - (ModifierOptionId, IngredientDefinitionId)
            // doğal bileşik anahtarı, "bu opsiyonda bu malzeme için tek delta" kısıtını da örtük sağlar.
            b.OwnsMany(x => x.IngredientDeltas, delta =>
            {
                delta.ToTable(ProductDbProperties.DbTablePrefix + "ModifierIngredientDeltas", ProductDbProperties.DbSchema);
                delta.WithOwner().HasForeignKey("ModifierOptionId");
                delta.HasKey("ModifierOptionId", nameof(ModifierIngredientDelta.IngredientDefinitionId));

                delta.Property(x => x.DeltaQuantity)
                    .HasPrecision(18, 4);

                delta.Property(x => x.UnitCode)
                    .IsRequired()
                    .HasMaxLength(10);
            });

            /* ========================================
             * INDEXES
             * ======================================== */
            b.HasIndex(x => x.TenantId);

            b.HasIndex(x => x.ModifierGroupId)
                .HasDatabaseName("IX_Product_ModifierOptions_ModifierGroupId");
        });

        builder.Entity<ModifierOptionOrganizationUnit>(b =>
        {
            //Configure table & schema name
            b.ToTable(ProductDbProperties.DbTablePrefix + "ModifierOptionOrganizationUnits", ProductDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.ModifierOptionId)
                .IsRequired();

            b.Property(x => x.OrganizationUnitId)
                .IsRequired();

            b.Property(x => x.IsAvailableForSale)
                .HasDefaultValue(false);

            b.Property(x => x.ExtraCharge)
                .HasPrecision(18, 4);

            /* ========================================
             * INDEXES
             * ======================================== */

            // Aynı opsiyon aynı şubede yalnızca bir kez tanımlı olabilir - ProductOrganizationUnit'in
            // (ProductVariantId, OrganizationUnitId) unique index'iyle AYNI gerekçe. FK YOK -
            // ProductModifierGroupAssignment İLE AYNI gerekçe (cross-referans bütünlüğü Application
            // katmanında sağlanır - ModifierGroupsAppService.DeleteAsync bu satırları opsiyonla
            // birlikte elle siler).
            b.HasIndex(x => new { x.ModifierOptionId, x.OrganizationUnitId })
                .IsUnique()
                .HasDatabaseName("IX_Product_ModifierOptionOrganizationUnits_ModifierOptionId_OrganizationUnitId");

            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId })
                .HasDatabaseName("IX_Product_ModifierOptionOrganizationUnits_TenantId_OrganizationUnitId");
        });

        builder.Entity<ProductModifierGroupAssignment>(b =>
        {
            //Configure table & schema name
            b.ToTable(ProductDbProperties.DbTablePrefix + "ProductModifierGroupAssignments", ProductDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            b.Property(x => x.ProductId)
                .IsRequired();

            b.Property(x => x.ModifierGroupId)
                .IsRequired();

            b.Property(x => x.DisplayOrder)
                .HasDefaultValue(0);

            /* ========================================
             * INDEXES
             * ======================================== */

            // Aynı ürün aynı gruba yalnızca bir kez atanabilir - Product.Variants gibi FK YOK
            // (ModifierGroup/Product farklı aggregate'lar, cross-referans bütünlüğü Application
            // katmanında sağlanır - ProductOrganizationUnit.SourceRecipeId İLE AYNI gerekçe).
            b.HasIndex(x => new { x.ProductId, x.ModifierGroupId })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Product_ProductModifierGroupAssignments_ProductId_ModifierGroupId");

            b.HasIndex(x => x.ModifierGroupId)
                .HasDatabaseName("IX_Product_ProductModifierGroupAssignments_ModifierGroupId");
        });

        /* ========================================
         * PRODUCT COMPONENT (bkz. REST-184 - kombo/set menü bileşeni, ProductVariantPrice İLE AYNI
         * desen: FK yok, cross-referans bütünlüğü Application katmanında sağlanır)
         * ======================================== */
        builder.Entity<ProductComponent>(b =>
        {
            b.ToTable(ProductDbProperties.DbTablePrefix + "ProductComponents", ProductDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            b.Property(x => x.ProductVariantId)
                .IsRequired();

            b.Property(x => x.ComponentProductVariantId)
                .IsRequired();

            b.Property(x => x.Quantity)
                .HasPrecision(18, 4);

            b.HasIndex(x => new { x.ProductVariantId, x.ComponentProductVariantId })
                .IsUnique()
                .HasDatabaseName("IX_Product_ProductComponents_ProductVariantId_ComponentProductVariantId");

            b.HasIndex(x => x.ComponentProductVariantId)
                .HasDatabaseName("IX_Product_ProductComponents_ComponentProductVariantId");
        });

        /* ========================================
         * MENU (bkz. REST-184 - zaman/gün/şube/kanal bazlı ürün gruplandırması, ModifierGroup İLE
         * AYNI tenant-geneli paylaşılan master data deseni; OrganizationUnits/SalesChannels owned
         * koleksiyonları Recipe.OrganizationUnits İLE AYNI "boş=kısıtsız" deseni)
         * ======================================== */
        builder.Entity<Menu>(b =>
        {
            b.ToTable(ProductDbProperties.DbTablePrefix + "Menus", ProductDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            b.Property(x => x.Name)
                .IsRequired()
                .HasMaxLength(MenuConsts.MaxNameLength);

            b.Property(x => x.Code)
                .IsRequired()
                .HasMaxLength(MenuConsts.MaxCodeLength);

            b.Property(x => x.StartTime)
                .IsRequired(false);

            b.Property(x => x.EndTime)
                .IsRequired(false);

            b.Property(x => x.ApplicableDays)
                .HasConversion<int>();

            b.Property(x => x.DisplayOrder)
                .HasDefaultValue(0);

            b.OwnsMany(x => x.OrganizationUnits, ou =>
            {
                ou.ToTable(ProductDbProperties.DbTablePrefix + "MenuOrganizationUnits", ProductDbProperties.DbSchema);

                ou.WithOwner()
                    .HasForeignKey("MenuId");

                ou.HasKey(x => x.Id);

                ou.Property(x => x.Id)
                    .ValueGeneratedNever();

                ou.Property(x => x.OrganizationUnitId)
                    .IsRequired();

                ou.HasIndex("MenuId", nameof(MenuOrganizationUnit.OrganizationUnitId))
                    .IsUnique()
                    .HasDatabaseName("IX_Product_MenuOrganizationUnits_MenuId_OrganizationUnitId");
            });

            b.OwnsMany(x => x.SalesChannels, sc =>
            {
                sc.ToTable(ProductDbProperties.DbTablePrefix + "MenuSalesChannels", ProductDbProperties.DbSchema);

                sc.WithOwner()
                    .HasForeignKey("MenuId");

                sc.Property(x => x.Channel)
                    .HasConversion<int>();

                sc.HasKey("MenuId", nameof(MenuSalesChannel.Channel));
            });

            b.HasIndex(x => new { x.TenantId, x.Code })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Product_Menus_TenantId_Code");

            b.HasIndex(x => x.TenantId);

            b.HasIndex(x => x.IsActive)
                .HasDatabaseName("IX_Product_Menus_IsActive");
        });

        /* ========================================
         * MENU ITEM (bkz. REST-184 - ProductModifierGroupAssignment İLE BİREBİR AYNI desen)
         * ======================================== */
        builder.Entity<MenuItem>(b =>
        {
            b.ToTable(ProductDbProperties.DbTablePrefix + "MenuItems", ProductDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            b.Property(x => x.MenuId)
                .IsRequired();

            b.Property(x => x.ProductVariantId)
                .IsRequired();

            b.Property(x => x.DisplayOrder)
                .HasDefaultValue(0);

            b.HasIndex(x => new { x.MenuId, x.ProductVariantId })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Product_MenuItems_MenuId_ProductVariantId");

            b.HasIndex(x => x.ProductVariantId)
                .HasDatabaseName("IX_Product_MenuItems_ProductVariantId");
        });

        /* ========================================
         * CAMPAIGN (bkz. REST-185 - zaman/gün/tarih-aralığı/ürün/varyant/kategori/menü/şube/kanal
         * bazlı indirim kampanyaları; Menu İLE AYNI tenant-geneli paylaşılan master data + owned-
         * koleksiyon "boş=kısıtsız" deseni, ProductVariants/Categories/Menus scope'u için de AYNI
         * desen genişletilmiş)
         * ======================================== */
        builder.Entity<Campaign>(b =>
        {
            b.ToTable(ProductDbProperties.DbTablePrefix + "Campaigns", ProductDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            b.Property(x => x.Name)
                .IsRequired()
                .HasMaxLength(CampaignConsts.MaxNameLength);

            b.Property(x => x.Code)
                .IsRequired()
                .HasMaxLength(CampaignConsts.MaxCodeLength);

            b.Property(x => x.DiscountType)
                .HasConversion<int>();

            b.Property(x => x.DiscountValue)
                .HasPrecision(18, 2);

            b.Property(x => x.StartTime)
                .IsRequired(false);

            b.Property(x => x.EndTime)
                .IsRequired(false);

            b.Property(x => x.ApplicableDays)
                .HasConversion<int>();

            b.Property(x => x.ValidFrom)
                .IsRequired(false);

            b.Property(x => x.ValidTo)
                .IsRequired(false);

            b.Property(x => x.DisplayOrder)
                .HasDefaultValue(0);

            b.OwnsMany(x => x.OrganizationUnits, ou =>
            {
                ou.ToTable(ProductDbProperties.DbTablePrefix + "CampaignOrganizationUnits", ProductDbProperties.DbSchema);

                ou.WithOwner()
                    .HasForeignKey("CampaignId");

                ou.HasKey(x => x.Id);

                ou.Property(x => x.Id)
                    .ValueGeneratedNever();

                ou.Property(x => x.OrganizationUnitId)
                    .IsRequired();

                ou.HasIndex("CampaignId", nameof(CampaignOrganizationUnit.OrganizationUnitId))
                    .IsUnique()
                    .HasDatabaseName("IX_Product_CampaignOrganizationUnits_CampaignId_OrganizationUnitId");
            });

            b.OwnsMany(x => x.SalesChannels, sc =>
            {
                sc.ToTable(ProductDbProperties.DbTablePrefix + "CampaignSalesChannels", ProductDbProperties.DbSchema);

                sc.WithOwner()
                    .HasForeignKey("CampaignId");

                sc.Property(x => x.Channel)
                    .HasConversion<int>();

                sc.HasKey("CampaignId", nameof(CampaignSalesChannel.Channel));
            });

            b.OwnsMany(x => x.ProductVariants, pv =>
            {
                pv.ToTable(ProductDbProperties.DbTablePrefix + "CampaignProductVariants", ProductDbProperties.DbSchema);

                pv.WithOwner()
                    .HasForeignKey("CampaignId");

                pv.HasKey(x => x.Id);

                pv.Property(x => x.Id)
                    .ValueGeneratedNever();

                pv.Property(x => x.ProductVariantId)
                    .IsRequired();

                pv.HasIndex("CampaignId", nameof(CampaignProductVariant.ProductVariantId))
                    .IsUnique()
                    .HasDatabaseName("IX_Product_CampaignProductVariants_CampaignId_ProductVariantId");
            });

            b.OwnsMany(x => x.Categories, cc =>
            {
                cc.ToTable(ProductDbProperties.DbTablePrefix + "CampaignCategories", ProductDbProperties.DbSchema);

                cc.WithOwner()
                    .HasForeignKey("CampaignId");

                cc.HasKey(x => x.Id);

                cc.Property(x => x.Id)
                    .ValueGeneratedNever();

                cc.Property(x => x.CategoryId)
                    .IsRequired();

                cc.HasIndex("CampaignId", nameof(CampaignCategory.CategoryId))
                    .IsUnique()
                    .HasDatabaseName("IX_Product_CampaignCategories_CampaignId_CategoryId");
            });

            b.OwnsMany(x => x.Menus, cm =>
            {
                cm.ToTable(ProductDbProperties.DbTablePrefix + "CampaignMenus", ProductDbProperties.DbSchema);

                cm.WithOwner()
                    .HasForeignKey("CampaignId");

                cm.HasKey(x => x.Id);

                cm.Property(x => x.Id)
                    .ValueGeneratedNever();

                cm.Property(x => x.MenuId)
                    .IsRequired();

                cm.HasIndex("CampaignId", nameof(CampaignMenu.MenuId))
                    .IsUnique()
                    .HasDatabaseName("IX_Product_CampaignMenus_CampaignId_MenuId");
            });

            b.HasIndex(x => new { x.TenantId, x.Code })
                .IsUnique()
                .HasFilter("[IsDeleted] = 0")
                .HasDatabaseName("IX_Product_Campaigns_TenantId_Code");

            b.HasIndex(x => x.TenantId);

            b.HasIndex(x => x.IsActive)
                .HasDatabaseName("IX_Product_Campaigns_IsActive");
        });
    }
}
