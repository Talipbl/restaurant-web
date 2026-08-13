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

            b.Property(x => x.ImageUrl)
                .HasMaxLength(500)
                .IsRequired(false);

            b.Property(x => x.IsAvailableInMenu)
                .HasDefaultValue(true);

            b.Property(x => x.IsActive)
                .HasDefaultValue(true);

            b.Property(x => x.DisplayOrder)
                .HasDefaultValue(0);

            // bkz. REST-200: satıldığında ne düşeceği. StockIngredientDefinitionId'ye BİLEREK FK
            // kurulmuyor - Inventory.IngredientDefinition, Product'ın kendi DbContext'inde
            // konfigüre edilmiyor; cross-module referans bütünlüğü Application katmanında
            // sağlanıyor (bkz. RecipeSubRecipe/Recipe.OutputIngredientDefinitionId - aynı desen).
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

            /* ========================================
             * RELATIONSHIPS
             * ======================================== */

            // Product -> ProductCategory (many-to-one)
            b.HasOne<ProductCategory>()
                .WithMany()
                .HasForeignKey(x => x.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);

            // Product -> ProductOrganizationUnit (one-to-many). Bu ilişki YALNIZCA burada
            // tanımlanmalı - ProductOrganizationUnit tarafında aynı ProductId FK'sı için
            // ikinci bir HasOne/HasMany çağrısı yapılırsa (isimsiz WithMany() ile), EF Core
            // bunu farklı bir ilişki sanıp ikinci, kullanılmayan bir "shadow" FK kolonu
            // (ör. "ProductId1") üretir; ProductOrganizationUnits.Any(...) sorguları da o
            // hayalet kolonu kullanıp hep boş sonuç döner.
            b.HasMany(x => x.ProductOrganizationUnits)
                .WithOne()
                .HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Cascade);

            /* ========================================
             * INDEXES
             * ======================================== */
            b.HasIndex(x => x.TenantId);

            // Code, tenant sınırları içinde benzersiz olmalı - bkz. ProductCategory'deki aynı
            // desen (COALESCE ile hesaplanan sütun + soft-delete filtresi) için gerekçe.
            b.Property<Guid>("TenantIdForUniqueness")
                .HasComputedColumnSql("COALESCE([TenantId], '00000000-0000-0000-0000-000000000000')", stored: true);

            b.HasIndex("TenantIdForUniqueness", nameof(Product.Code))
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

        builder.Entity<ProductOrganizationUnit>(b =>
        {
            //Configure table & schema name
            b.ToTable(ProductDbProperties.DbTablePrefix + "ProductOrganizationUnits", ProductDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            b.Property(x => x.ProductId)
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

            // Product -> ProductOrganizationUnit ilişkisi Product entity'sinin konfigürasyonunda
            // (HasMany(x => x.ProductOrganizationUnits)) tanımlanıyor; burada tekrar tanımlanırsa
            // EF Core aynı ProductId FK'sı için ikinci, adsız bir ilişki daha oluşturuyor
            // (shadow "ProductId1" kolonu - bkz. geçmiş migration hatası).

            /* ========================================
             * INDEXES
             * ======================================== */

            // Aynı ürün aynı şubede yalnızca bir kez açık olabilir
            b.HasIndex(x => new { x.ProductId, x.OrganizationUnitId })
                .IsUnique()
                .HasDatabaseName("IX_Product_ProductOrganizationUnits_ProductId_OrganizationUnitId");

            b.HasIndex(x => new { x.TenantId, x.OrganizationUnitId })
                .HasDatabaseName("IX_Product_ProductOrganizationUnits_TenantId_OrganizationUnitId");

            // bkz. REST-178 - bir reçete silinirken kaynak olduğu TÜM satırları bulmak için
            // (ClearProductCostBySourceRecipeIdAsync).
            b.HasIndex(x => x.SourceRecipeId)
                .HasDatabaseName("IX_Product_ProductOrganizationUnits_SourceRecipeId");
        });

        builder.Entity<ProductCostSnapshot>(b =>
        {
            //Configure table & schema name
            b.ToTable(ProductDbProperties.DbTablePrefix + "ProductCostSnapshots", ProductDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            b.Property(x => x.ProductId)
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

            // Bir ürünün bir şubedeki maliyet trendi için (tarihe göre - CreationTime)
            b.HasIndex(x => new { x.ProductId, x.OrganizationUnitId, x.CreationTime })
                .HasDatabaseName("IX_Product_ProductCostSnapshots_ProductId_OrganizationUnitId_CreationTime");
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

            // Code, tenant sınırları içinde benzersiz olmalı - tek başına global unique index
            // farklı tenant'ların aynı kodu kullanmasını (yanlışlıkla) engelliyordu. TenantId
            // nullable (host = null) olduğundan SQL Server'ın "NULL != NULL" davranışı host'a ait
            // birden fazla satırın aynı kodu almasına izin verirdi - hesaplanan bir sütunla
            // (COALESCE) normalize ediyoruz.
            b.Property<Guid>("TenantIdForUniqueness")
                .HasComputedColumnSql("COALESCE([TenantId], '00000000-0000-0000-0000-000000000000')", stored: true);

            b.HasIndex("TenantIdForUniqueness", nameof(ProductCategory.Code))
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
    }
}
