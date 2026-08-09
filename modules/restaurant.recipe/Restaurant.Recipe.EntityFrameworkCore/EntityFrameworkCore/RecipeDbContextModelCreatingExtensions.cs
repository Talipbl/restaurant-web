using Microsoft.EntityFrameworkCore;
using Restaurant.Inventory.Entities;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Restaurant.Recipes.EntityFrameworkCore;

public static class RecipeDbContextModelCreatingExtensions
{
    public static void ConfigureRecipe(
        this ModelBuilder builder)
    {
        Check.NotNull(builder, nameof(builder));
        builder.Ignore<ExtraPropertyDictionary>();
        builder.Entity<Recipe>(b =>
        {
            //Configure table & schema name
            b.ToTable(RecipeDbProperties.DbTablePrefix + "Recipes", RecipeDbProperties.DbSchema);

            b.ConfigureByConvention();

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
            //b.HasOne<Product.Entities.Product>()
            //    .WithMany()
            //    .HasForeignKey(r => r.ProductId)
            //    .OnDelete(DeleteBehavior.Restrict); // Product silinirse Recipe silinmesin

            /* ========================================
             * OWNED COLLECTION: Items (RecipeItem)
             * ======================================== */

            b.OwnsMany(x => x.Items, item =>
            {
                item.ToTable(RecipeDbProperties.DbTablePrefix + "RecipeItems", RecipeDbProperties.DbSchema);

                item.WithOwner()
                    .HasForeignKey("RecipeId"); // Shadow property

                item.HasKey(i => i.Id);

                item.Property(i => i.Id)
                    .ValueGeneratedNever();

                item.Property(i => i.IngredientId)
                    .IsRequired();

                item.Property(i => i.Quantity)
                    .HasPrecision(18, 4)
                    .IsRequired();

                item.Property(i => i.UnitCode)
                    .HasMaxLength(10)
                    .IsRequired();

                item.Property(i => i.DisplayOrder)
                    .HasDefaultValue(0);

                item.Property(i => i.Notes)
                    .HasMaxLength(RecipeConsts.MaxItemNotesLength)
                    .IsRequired(false);

                // ✅ RecipeItem -> IngredientDefinition (many-to-one)
                // NOT: IngredientId adı tarihsel olarak korundu ama artık şubeye özel Ingredient
                // (stok) kaydına değil, tenant geneli IngredientDefinition'a işaret ediyor (bkz.
                // RecipeAppService). FK de buna göre IngredientDefinition tablosuna kurulmalı -
                // eskiden yanlışlıkla Ingredient'a kurulmuştu, bu da gerçek (FK kontrolü açık)
                // veritabanlarında INSERT sırasında constraint ihlaline yol açıyordu.
                item.HasOne<IngredientDefinition>()
                    .WithMany()
                    .HasForeignKey(i => i.IngredientId)
                    .OnDelete(DeleteBehavior.Restrict);

                /* ========================================
                 * INDEXES
                 * ======================================== */

                item.HasIndex("RecipeId")
                    .HasDatabaseName("IX_RecipeItems_RecipeId");

                item.HasIndex(i => i.IngredientId)
                    .HasDatabaseName("IX_RecipeItems_IngredientId");

                item.HasIndex("RecipeId", nameof(RecipeItem.DisplayOrder))
                    .HasDatabaseName("IX_RecipeItems_RecipeId_DisplayOrder");
            });

            /* ========================================
             * OWNED COLLECTION: SubRecipes (RecipeSubRecipe) - bkz. REST-174
             * ======================================== */

            b.OwnsMany(x => x.SubRecipes, sr =>
            {
                sr.ToTable(RecipeDbProperties.DbTablePrefix + "RecipeSubRecipes", RecipeDbProperties.DbSchema);

                sr.WithOwner()
                    .HasForeignKey("RecipeId"); // Shadow property

                sr.HasKey(x => x.Id);

                sr.Property(x => x.Id)
                    .ValueGeneratedNever();

                sr.Property(x => x.SubRecipeId)
                    .IsRequired();

                sr.Property(x => x.IsStockTracked)
                    .IsRequired();

                sr.Property(x => x.IngredientDefinitionId)
                    .IsRequired(false);

                sr.Property(x => x.Quantity)
                    .HasPrecision(18, 4)
                    .IsRequired();

                sr.Property(x => x.UnitCode)
                    .HasMaxLength(10)
                    .IsRequired(false);

                sr.Property(x => x.DisplayOrder)
                    .HasDefaultValue(0);

                sr.Property(x => x.Notes)
                    .HasMaxLength(RecipeConsts.MaxItemNotesLength)
                    .IsRequired(false);

                // SubRecipeId -> Recipe (kendine referanslı FK, aynı tabloya). Restrict: alt
                // reçete olarak kullanılan bir reçete silinemez (bkz. REST-174 madde 2 - eskiden
                // hiç FK yoktu, silinen reçeteye referans kalabiliyordu). RecipeAppService.DeleteAsync
                // ayrıca dostane bir ön kontrol yapar (bkz. GetListBySubRecipeIdAsync) - bu FK son çare.
                sr.HasOne<Recipe>()
                    .WithMany()
                    .HasForeignKey(x => x.SubRecipeId)
                    .OnDelete(DeleteBehavior.Restrict);

                // IngredientDefinitionId -> IngredientDefinition (yalnızca IsStockTracked=true iken dolu)
                sr.HasOne<IngredientDefinition>()
                    .WithMany()
                    .HasForeignKey(x => x.IngredientDefinitionId)
                    .OnDelete(DeleteBehavior.Restrict);

                sr.HasIndex("RecipeId")
                    .HasDatabaseName("IX_RecipeSubRecipes_RecipeId");

                sr.HasIndex(x => x.SubRecipeId)
                    .HasDatabaseName("IX_RecipeSubRecipes_SubRecipeId");

                sr.HasIndex(x => x.IngredientDefinitionId)
                    .HasDatabaseName("IX_RecipeSubRecipes_IngredientDefinitionId");
            });

            /* ========================================
             * OWNED COLLECTION: OrganizationUnits (RecipeOrganizationUnit)
             * Boş koleksiyon = tenant geneli (tüm şubeler); dolu ise yalnızca listelenen
             * şube(ler)de geçerli - bkz. Recipe.IsTenantWide/IsAvailableIn.
             * ======================================== */

            b.OwnsMany(x => x.OrganizationUnits, ou =>
            {
                ou.ToTable(RecipeDbProperties.DbTablePrefix + "RecipeOrganizationUnits", RecipeDbProperties.DbSchema);

                ou.WithOwner()
                    .HasForeignKey("RecipeId"); // Shadow property

                ou.HasKey(x => x.Id);

                ou.Property(x => x.Id)
                    .ValueGeneratedNever();

                ou.Property(x => x.OrganizationUnitId)
                    .IsRequired();

                ou.HasIndex("RecipeId")
                    .HasDatabaseName("IX_RecipeOrganizationUnits_RecipeId");

                ou.HasIndex(x => x.OrganizationUnitId)
                    .HasDatabaseName("IX_RecipeOrganizationUnits_OrganizationUnitId");

                // Aynı reçete aynı şubede yalnızca bir kez listelenebilir
                ou.HasIndex("RecipeId", nameof(RecipeOrganizationUnit.OrganizationUnitId))
                    .IsUnique()
                    .HasDatabaseName("IX_RecipeOrganizationUnits_RecipeId_OrganizationUnitId");
            });

            /* ========================================
             * INDEXES (Recipe)
             * ======================================== */

            b.HasIndex(x => x.TenantId);

            // ProductId ile arama için
            b.HasIndex(x => x.ProductId)
                .HasDatabaseName("IX_Recipes_ProductId");

            // IsActive filtresi için
            b.HasIndex(x => x.IsActive)
                .HasDatabaseName("IX_Recipes_IsActive");

            // Composite: ProductId + IsActive (aktif reçete bulma için; şube eşleşmesi artık
            // OrganizationUnits ara tablosu üzerinden uygulama katmanında kontrol ediliyor -
            // bkz. RecipeAppService.ValidateRecipeScopeAsync)
            b.HasIndex(x => new { x.ProductId, x.IsActive })
                .HasDatabaseName("IX_Recipes_ProductId_IsActive");

            // Soft delete filtresi
            //b.HasQueryFilter(x => !x.IsDeleted);
        });
    }
}
