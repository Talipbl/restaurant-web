using Microsoft.EntityFrameworkCore;
using Restaurant.Inventory.Entities;
using Volo.Abp;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Restaurant.Recipe.EntityFrameworkCore;

public static class RecipeDbContextModelCreatingExtensions
{
    public static void ConfigureRecipe(
        this ModelBuilder builder)
    {
        Check.NotNull(builder, nameof(builder));

        builder.Entity<Recipe>(b =>
        {
            //Configure table & schema name
            b.ToTable(RecipeDbProperties.DbTablePrefix + "Recipes", RecipeDbProperties.DbSchema);

            b.ConfigureByConvention();

            // Primary Key
            b.HasKey(x => x.Id);

            /* ========================================
             * SCALAR PROPERTIES
             * ======================================== */

            b.Property(x => x.ProductId)
                .IsRequired();

            b.Property(x => x.Name)
                .HasMaxLength(RecipeConsts.MaxNameLength)
                .IsRequired(false);

            b.Property(x => x.Description)
                .HasMaxLength(RecipeConsts.MaxDescriptionLength)
                .IsRequired(false);

            b.Property(x => x.PortionSize)
                .HasPrecision(18, 4)
                .HasDefaultValue(1);

            b.Property(x => x.PortionUnit)
                .HasMaxLength(RecipeConsts.MaxPortionUnitLength)
                .IsRequired()
                .HasDefaultValue("pcs");

            b.Property(x => x.IsActive)
                .HasDefaultValue(true);

            /* ========================================
             * RELATIONSHIPS
             * ======================================== */

            // Recipe -> Product (many-to-one)
            b.HasOne<Product.Entities.Product>()
                .WithMany()
                .HasForeignKey(r => r.ProductId)
                .OnDelete(DeleteBehavior.Restrict); // Product silinirse Recipe silinmesin

            /* ========================================
             * OWNED COLLECTION: Items (RecipeItem)
             * ======================================== */

            b.OwnsMany(x => x.Items, item =>
            {
                // Ayrı tablo
                item.ToTable(RecipeDbProperties.DbTablePrefix + "RecipeItems", RecipeDbProperties.DbSchema);

                // Owner ilişkisi + Foreign Key
                item.WithOwner()
                    .HasForeignKey("RecipeId");

                // Primary Key (RecipeItem'ın kendi Id'si)
                item.HasKey(i => i.Id);

                item.Property(i => i.Id)
                    .ValueGeneratedNever(); // Guid manuel set edilir (RecipeItem constructor'da)

                // IngredientId
                item.Property(i => i.IngredientId)
                    .IsRequired();

                // Quantity
                item.Property(i => i.Quantity)
                    .HasPrecision(18, 4)
                    .IsRequired();

                // UnitCode
                item.Property(i => i.UnitCode)
                    .HasMaxLength(10)
                    .IsRequired();

                // DisplayOrder
                item.Property(i => i.DisplayOrder)
                    .HasDefaultValue(0);

                // Notes
                item.Property(i => i.Notes)
                    .HasMaxLength(RecipeConsts.MaxItemNotesLength)
                    .IsRequired(false);

                /* ========================================
                 * RELATIONSHIPS (RecipeItem -> Ingredient)
                 * ======================================== */

                // RecipeItem -> Ingredient (many-to-one)
                item.HasOne<Ingredient>()
                    .WithMany()
                    .HasForeignKey(i => i.IngredientId)
                    .OnDelete(DeleteBehavior.Restrict); // Ingredient silinirse RecipeItem silinmesin

                /* ========================================
                 * INDEXES (RecipeItem)
                 * ======================================== */

                // RecipeId index (owner FK) - EF Core otomatik ekler ama belirtebiliriz
                item.HasIndex("RecipeId")
                    .HasDatabaseName("IX_RecipeItems_RecipeId");

                // IngredientId ile arama için
                item.HasIndex(i => i.IngredientId)
                    .HasDatabaseName("IX_RecipeItems_IngredientId");

                // Composite: Recipe + DisplayOrder (sıralama için)
                item.HasIndex("RecipeId", nameof(RecipeItem.DisplayOrder))
                    .HasDatabaseName("IX_RecipeItems_RecipeId_DisplayOrder");
            });

            /* ========================================
             * INDEXES (Recipe)
             * ======================================== */

            // ProductId ile arama için
            b.HasIndex(x => x.ProductId)
                .HasDatabaseName("IX_Recipes_ProductId");

            // IsActive filtresi için
            b.HasIndex(x => x.IsActive)
                .HasDatabaseName("IX_Recipes_IsActive");

            // Composite: ProductId + IsActive (aktif reçete bulma için)
            b.HasIndex(x => new { x.ProductId, x.IsActive })
                .HasDatabaseName("IX_Recipes_ProductId_IsActive");

            /* ========================================
             * ABP AUDIT PROPERTIES
             * ======================================== */

            b.Property(x => x.CreationTime)
                .IsRequired();

            b.Property(x => x.CreatorId)
                .IsRequired(false);

            b.Property(x => x.LastModificationTime)
                .IsRequired(false);

            b.Property(x => x.LastModifierId)
                .IsRequired(false);

            b.Property(x => x.IsDeleted)
                .HasDefaultValue(false);

            b.Property(x => x.DeletionTime)
                .IsRequired(false);

            b.Property(x => x.DeleterId)
                .IsRequired(false);

            // Soft delete filtresi
            //b.HasQueryFilter(x => !x.IsDeleted);
        });
    }
}
