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

            // bkz. REST-202: eski zorunlu ProductId, nullable OutputProductId'ye dönüştü (kolon adı
            // o zaman BİLEREK korunmuştu). bkz. REST-203: artık hedef değişiyor (Product DEĞİL,
            // ProductVariant) - bu GERÇEK bir veri migration'ı gerektirir (bkz.
            // REST203_ProductVariant migration'ı), bu yüzden kolon da fiziksel olarak
            // ProductVariantId'ye taşınıyor (artık HasColumnName override'ı yok).
            b.Property(x => x.OutputProductVariantId)
                .IsRequired(false);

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

            // bkz. REST-177 - canlı içeriğin hangi versiyon numarasında/ne zamandan beri geçerli
            // olduğu. Mevcut satırlar için migration'da CreationTime'a doldurulur (bkz. Up metodu).
            b.Property(x => x.CurrentVersionNumber)
                .HasDefaultValue(1);

            b.Property(x => x.CurrentVersionValidFrom)
                .IsRequired();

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

                // bkz. REST-199 - property IngredientDefinitionId olarak yeniden adlandırıldı
                // (tenant geneli IngredientDefinition'a işaret ettiğini yansıtır), ama fiziksel
                // kolon adı HasColumnName ile korunuyor - migration'a gerek kalmaz, veri kaybı yok.
                item.Property(i => i.IngredientDefinitionId)
                    .HasColumnName("IngredientId")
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

                // ✅ RecipeItem -> IngredientDefinition (many-to-one). FK IngredientDefinition
                // tablosuna kurulu (bkz. REST-199 - property adı artık bunu doğru yansıtıyor).
                item.HasOne<IngredientDefinition>()
                    .WithMany()
                    .HasForeignKey(i => i.IngredientDefinitionId)
                    .OnDelete(DeleteBehavior.Restrict);

                /* ========================================
                 * INDEXES
                 * ======================================== */

                item.HasIndex("RecipeId")
                    .HasDatabaseName("IX_RecipeItems_RecipeId");

                item.HasIndex(i => i.IngredientDefinitionId)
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

                sr.Property(x => x.Quantity)
                    .HasPrecision(18, 4)
                    .IsRequired();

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

                sr.HasIndex("RecipeId")
                    .HasDatabaseName("IX_RecipeSubRecipes_RecipeId");

                sr.HasIndex(x => x.SubRecipeId)
                    .HasDatabaseName("IX_RecipeSubRecipes_SubRecipeId");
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

            // OutputProductVariantId ile arama için
            b.HasIndex(x => x.OutputProductVariantId)
                .HasDatabaseName("IX_Recipes_ProductVariantId");

            // OutputIngredientDefinitionId ile arama için (bkz. REST-175 - üretilebilir reçeteler)
            b.HasIndex(x => x.OutputIngredientDefinitionId)
                .HasDatabaseName("IX_Recipes_OutputIngredientDefinitionId");

            // IsActive filtresi için
            b.HasIndex(x => x.IsActive)
                .HasDatabaseName("IX_Recipes_IsActive");

            // Composite: OutputProductVariantId + IsActive (aktif reçete bulma için; şube eşleşmesi
            // artık OrganizationUnits ara tablosu üzerinden uygulama katmanında kontrol ediliyor -
            // bkz. RecipeAppService.ValidateRecipeScopeAsync)
            b.HasIndex(x => new { x.OutputProductVariantId, x.IsActive })
                .HasDatabaseName("IX_Recipes_ProductVariantId_IsActive");

            // Soft delete filtresi
            //b.HasQueryFilter(x => !x.IsDeleted);
        });

        /* ========================================
         * RECIPE VERSION (bkz. REST-177) - kapanmış geçmiş halin donmuş görüntüsü, Recipe'den
         * BİLEREK AYRI bir aggregate (owned koleksiyon DEĞİL) - bkz. RecipeVersion sınıf dokümanı.
         * ======================================== */

        builder.Entity<RecipeVersion>(b =>
        {
            b.ToTable(RecipeDbProperties.DbTablePrefix + "RecipeVersions", RecipeDbProperties.DbSchema);

            b.ConfigureByConvention();

            b.HasKey(x => x.Id);

            b.Property(x => x.RecipeId)
                .IsRequired();

            b.Property(x => x.VersionNumber)
                .IsRequired();

            b.Property(x => x.ValidFrom)
                .IsRequired();

            b.Property(x => x.ValidTo)
                .IsRequired();

            b.Property(x => x.PortionSize)
                .HasPrecision(18, 4)
                .IsRequired();

            b.Property(x => x.PortionUnit)
                .HasMaxLength(RecipeConsts.MaxPortionUnitLength)
                .IsRequired();

            b.Property(x => x.OutputIngredientDefinitionId)
                .IsRequired(false);

            // Recipe (kapanan versiyonun ait olduğu canlı baş kayıt) silinemez zaten (bkz.
            // RecipeAppService.DeleteAsync - alt reçete olarak kullanılan reçeteler için FK
            // koruması); yine de Restrict, geçmişe dönük kayıtlar hiçbir zaman cascade ile silinmemeli.
            b.HasOne<Recipe>()
                .WithMany()
                .HasForeignKey(x => x.RecipeId)
                .OnDelete(DeleteBehavior.Restrict);

            b.HasIndex(x => x.RecipeId)
                .HasDatabaseName("IX_RecipeVersions_RecipeId");

            // FindValidAsync (ValidFrom <= asOf < ValidTo) ve versiyon numarasıyla arama için.
            b.HasIndex(x => new { x.RecipeId, x.VersionNumber })
                .IsUnique()
                .HasDatabaseName("IX_RecipeVersions_RecipeId_VersionNumber");

            b.HasIndex(x => new { x.RecipeId, x.ValidFrom, x.ValidTo })
                .HasDatabaseName("IX_RecipeVersions_RecipeId_ValidFrom_ValidTo");

            b.OwnsMany(x => x.Items, item =>
            {
                item.ToTable(RecipeDbProperties.DbTablePrefix + "RecipeVersionItems", RecipeDbProperties.DbSchema);

                item.WithOwner().HasForeignKey("RecipeVersionId");

                item.HasKey(i => i.Id);
                item.Property(i => i.Id).ValueGeneratedNever();

                // bkz. REST-199 - RecipeItem ile AYNI rename/HasColumnName deseni.
                item.Property(i => i.IngredientDefinitionId)
                    .HasColumnName("IngredientId")
                    .IsRequired();

                item.Property(i => i.Quantity)
                    .HasPrecision(18, 4)
                    .IsRequired();

                item.Property(i => i.UnitCode)
                    .HasMaxLength(10)
                    .IsRequired();

                item.Property(i => i.Notes)
                    .HasMaxLength(RecipeConsts.MaxItemNotesLength)
                    .IsRequired(false);

                // IngredientDefinition silinemez zaten (RecipeItem ile aynı FK koruması) - geçmişe
                // dönük kayıt burada da Restrict.
                item.HasOne<IngredientDefinition>()
                    .WithMany()
                    .HasForeignKey(i => i.IngredientDefinitionId)
                    .OnDelete(DeleteBehavior.Restrict);

                item.HasIndex("RecipeVersionId")
                    .HasDatabaseName("IX_RecipeVersionItems_RecipeVersionId");
            });

            b.OwnsMany(x => x.SubRecipes, sr =>
            {
                sr.ToTable(RecipeDbProperties.DbTablePrefix + "RecipeVersionSubRecipes", RecipeDbProperties.DbSchema);

                sr.WithOwner().HasForeignKey("RecipeVersionId");

                sr.HasKey(x => x.Id);
                sr.Property(x => x.Id).ValueGeneratedNever();

                sr.Property(x => x.SubRecipeId)
                    .IsRequired();

                sr.Property(x => x.Quantity)
                    .HasPrecision(18, 4)
                    .IsRequired();

                sr.Property(x => x.Notes)
                    .HasMaxLength(RecipeConsts.MaxItemNotesLength)
                    .IsRequired(false);

                sr.HasOne<Recipe>()
                    .WithMany()
                    .HasForeignKey(x => x.SubRecipeId)
                    .OnDelete(DeleteBehavior.Restrict);

                sr.HasIndex("RecipeVersionId")
                    .HasDatabaseName("IX_RecipeVersionSubRecipes_RecipeVersionId");
            });

            // Soft delete filtresi
            //b.HasQueryFilter(x => !x.IsDeleted);
        });
    }
}
