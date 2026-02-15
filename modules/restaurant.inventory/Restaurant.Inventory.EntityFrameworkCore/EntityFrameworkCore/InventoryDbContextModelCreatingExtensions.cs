using Microsoft.EntityFrameworkCore;
using Restaurant.Inventory.Entities;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Restaurant.Inventory.EntityFrameworkCore;

public static class InventoryDbContextModelCreatingExtensions
{
    public static void ConfigureInventory(
        this ModelBuilder builder)
    {
        Check.NotNull(builder, nameof(builder));

        builder.Entity<Ingredient>(b =>
        {
            //Configure table & schema name
            b.ToTable(InventoryDbProperties.DbTablePrefix + "Ingredients", InventoryDbProperties.DbSchema);

            b.ConfigureByConvention();

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.Name)
                .IsRequired()
                .HasMaxLength(IngredientConsts.MaxNameLength);

            b.Property(x => x.Code)
                .IsRequired()
                .HasMaxLength(IngredientConsts.MaxCodeLength);

            b.Property(x => x.Description)
                .HasMaxLength(IngredientConsts.MaxDescriptionLength);

            b.Property(x => x.CurrentStock)
                .HasPrecision(18, 4)
                .HasDefaultValue(0);

            b.Property(x => x.ReorderPoint)
                .HasPrecision(18, 4)
                .HasDefaultValue(0);

            b.Property(x => x.TargetStockLevel)
                .HasPrecision(18, 4)
                .IsRequired(false);

            b.Property(x => x.UnitCost)
                .HasPrecision(18, 4);

            b.Property(x => x.Currency)
                .IsRequired()
                .HasMaxLength(3)
                .HasDefaultValue("TRY");

            b.Property(x => x.PreferredSupplierId)
                .IsRequired(false);

            b.Property(x => x.LeadTimeDays)
                .IsRequired(false);

            b.Property(x => x.IsActive)
                .HasDefaultValue(true);

            /* ========================================
             * INDEXES
             * ======================================== */

            // Code unique olmalı
            b.HasIndex(x => x.Code)
                .IsUnique()
                .HasDatabaseName("IX_Ingredients_Code");

            // Name üzerinde arama için index
            b.HasIndex(x => x.Name)
                .HasDatabaseName("IX_Ingredients_Name");

            // IsActive filtresi için index
            b.HasIndex(x => x.IsActive)
                .HasDatabaseName("IX_Ingredients_IsActive");

            /* ========================================
             * VALUE OBJECT: BaseUnit (Owned Type)
             * ======================================== */

            b.OwnsOne(x => x.BaseUnit, unit =>
            {
                unit.Property(u => u.Code)
                    .HasColumnName("BaseUnitCode")
                    .HasMaxLength(10)
                    .IsRequired();

                unit.Property(u => u.Name)
                    .HasColumnName("BaseUnitName")
                    .HasMaxLength(50)
                    .IsRequired();

                unit.Property(u => u.Type)
                    .HasColumnName("BaseUnitType")
                    .IsRequired();
            });

            /* ========================================
             * OWNED COLLECTION: UnitConversions
             * ======================================== */

            b.OwnsMany(x => x.UnitConversions, conversion =>
            {
                // Ayrı tablo
                conversion.ToTable(InventoryDbProperties.DbTablePrefix + "IngredientUnitConversions", InventoryDbProperties.DbSchema);

                // Owner ilişkisi + Foreign Key
                conversion.WithOwner()
                    .HasForeignKey("IngredientId");

                // Shadow property: Id (PK)
                conversion.Property<int>("Id")
                    .ValueGeneratedOnAdd();

                conversion.HasKey("Id");

                // ConversionFactor
                conversion.Property(c => c.ConversionFactor)
                    .HasPrecision(18, 6)
                    .IsRequired();

                // Bayraklar
                conversion.Property(c => c.IsForPurchase)
                    .HasDefaultValue(true);

                conversion.Property(c => c.IsForRecipe)
                    .HasDefaultValue(true);

                // Nested owned type: AlternativeUnit
                conversion.OwnsOne(c => c.AlternativeUnit, unit =>
                {
                    unit.Property(u => u.Code)
                        .HasColumnName("UnitCode")
                        .HasMaxLength(10)
                        .IsRequired();

                    unit.Property(u => u.Name)
                        .HasColumnName("UnitName")
                        .HasMaxLength(50)
                        .IsRequired();

                    unit.Property(u => u.Type)
                        .HasColumnName("UnitType")
                        .IsRequired();
                });

                // Index: IngredientId üzerinde (FK)
                conversion.HasIndex("IngredientId")
                    .HasDatabaseName("IX_IngredientUnitConversions_IngredientId");
            });

            // Soft delete filtresi (ABP otomatik ekler)
            //b.HasQueryFilter(x => !x.IsDeleted);
        });

        builder.Entity<StockTransaction>(b =>
        {
            //Configure table & schema name
            b.ToTable(InventoryDbProperties.DbTablePrefix + "StockTransactions", InventoryDbProperties.DbSchema);

            // Primary Key
            b.HasKey(x => x.Id);

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.IngredientId)
                .IsRequired();

            b.Property(x => x.Quantity)
                .HasPrecision(18, 4)
                .IsRequired();

            b.Property(x => x.Type)
                .IsRequired();

            b.Property(x => x.ReferenceNumber)
                .HasMaxLength(StockTransactionConsts.MaxReferenceNumberLength)
                .IsRequired(false);

            b.Property(x => x.Notes)
                .HasMaxLength(StockTransactionConsts.MaxNotesLength)
                .IsRequired(false);

            b.Property(x => x.UnitCost)
                .HasPrecision(18, 4)
                .IsRequired();

            /* ========================================
             * RELATIONSHIPS
             * ======================================== */

            // StockTransaction -> Ingredient (many-to-one)
            b.HasOne(x => x.Ingredient)
                .WithMany()
                .HasForeignKey(x => x.IngredientId)
                .OnDelete(DeleteBehavior.Restrict); // Ingredient silinirse transaction silinmesin

            /* ========================================
             * INDEXES
             * ======================================== */

            // IngredientId ile sorgu için
            b.HasIndex(x => x.IngredientId)
                .HasDatabaseName("IX_StockTransactions_IngredientId");

            // Tarih bazlı raporlar için
            b.HasIndex(x => x.CreationTime)
                .HasDatabaseName("IX_StockTransactions_CreationTime");

            // ReferenceNumber ile arama için
            b.HasIndex(x => x.ReferenceNumber)
                .HasDatabaseName("IX_StockTransactions_ReferenceNumber");

            // Type bazlı filtreleme için
            b.HasIndex(x => x.Type)
                .HasDatabaseName("IX_StockTransactions_Type");

            // Composite index: Ingredient + Date (raporlama için)
            b.HasIndex(x => new { x.IngredientId, x.CreationTime })
                .HasDatabaseName("IX_StockTransactions_IngredientId_CreationTime");
        });
    }
}
