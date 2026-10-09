using Microsoft.EntityFrameworkCore;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Order.Entities;
using Restaurant.Order.EntityFrameworkCore;
using Restaurant.Products.Entities;
using Restaurant.Products.EntityFrameworkCore;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Dtos;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Restaurant.Sync.Runtime
{
    /// <summary>
    /// Buluttan gelen snapshot'ı kutunun veritabanına uygular.
    ///
    /// <para>
    /// <b>Katalog kutuda SALT KOPYADIR ve domain metotlarından geçmez:</b> invariant'lar bulutta
    /// zorlanır, bazıları kutuda olmayan veriye bakar. Merkezde geçerli bir kaydı kutu reddederse
    /// şube sessizce eski fiyatla satar; bu yüzden yazma EF seviyesinde, alan alan yapılır.
    /// </para>
    ///
    /// <para>
    /// <b>Atomiklik çağıranın sorumluluğu.</b> Bu sınıf tek bir iş biriminin içinde çalışır ve
    /// commit ETMEZ; snapshot ya tümüyle uygulanır ya hiç (bkz. <see cref="CatalogSyncService"/>).
    /// Yarım uygulanmış katalogla satış yapılmaz.
    /// </para>
    /// </summary>
    public class CatalogSnapshotApplier : ICatalogSnapshotApplier, ITransientDependency
    {
        private readonly IDbContextProvider<IProductDbContext> _productDbContextProvider;
        private readonly IDbContextProvider<IOrderDbContext> _orderDbContextProvider;
        private readonly ICurrentOrganizationUnit _currentOrganizationUnit;
        private readonly IDataFilter _dataFilter;
        private readonly DownstreamChannelStatus _channelStatus;

        public CatalogSnapshotApplier(
            IDbContextProvider<IProductDbContext> productDbContextProvider,
            IDbContextProvider<IOrderDbContext> orderDbContextProvider,
            ICurrentOrganizationUnit currentOrganizationUnit,
            IDataFilter dataFilter,
            DownstreamChannelStatus channelStatus)
        {
            _productDbContextProvider = productDbContextProvider;
            _orderDbContextProvider = orderDbContextProvider;
            _currentOrganizationUnit = currentOrganizationUnit;
            _dataFilter = dataFilter;
            _channelStatus = channelStatus;
        }

        /// <summary>
        /// Soft delete filtresi yazım boyunca KAPALI: bulut silinmiş kayıtları "silindi" işaretiyle
        /// gönderir ve kutu onları öyle saklar. Filtre açık kalsaydı aynı kayıt yeniden geldiğinde
        /// arama onu göremez, uygulayıcı yeniden eklemeye çalışır ve birincil anahtar ihlaliyle bütün
        /// katalog turu düşerdi — silinmiş bir barkodu olan tek ürün kanalı kalıcı olarak durduruyordu
        /// (VM kurulum testi, 30 Eylül 2026). Bulut tarafı snapshot'ı da aynı filtre kapalı üretir.
        /// </summary>
        public async Task<int> ApplyAsync(CatalogSnapshotDto snapshot, CancellationToken cancellationToken = default)
        {
            using (_dataFilter.Disable<ISoftDelete>())
            {
                return await ApplyWithDeletedVisibleAsync(snapshot, cancellationToken);
            }
        }

        private async Task<int> ApplyWithDeletedVisibleAsync(CatalogSnapshotDto snapshot, CancellationToken cancellationToken)
        {
            var dbContext = await _productDbContextProvider.GetDbContextAsync();
            var organizationUnitId = OrganizationUnitContextGuard
                .GetRequiredCurrentOrganizationUnitId(_currentOrganizationUnit);
            var applied = 0;

            applied += await UpsertAsync<ProductCategory, CatalogCategoryDto>(
                dbContext, snapshot.Categories, cancellationToken);

            foreach (var product in snapshot.Products)
            {
                applied += await UpsertOneAsync<Product>(dbContext, product.Id, product, cancellationToken);

                applied += await UpsertAsync<ProductModifierGroupAssignment, CatalogProductModifierGroupDto>(
                    dbContext, product.ModifierGroups, cancellationToken, extra: _ => new Dictionary<string, object?>
                    {
                        ["ProductId"] = product.Id
                    });

                foreach (var variant in product.Variants)
                {
                    applied += await UpsertOneAsync<ProductVariant>(
                        dbContext, variant.Id, variant, cancellationToken, extra: new Dictionary<string, object?>
                        {
                            ["ProductId"] = product.Id
                        });

                    applied += await UpsertAsync<ProductVariantPrice, CatalogVariantPriceDto>(
                        dbContext, variant.Prices, cancellationToken, extra: _ => new Dictionary<string, object?>
                        {
                            ["ProductVariantId"] = variant.Id
                        });

                    applied += await UpsertAsync<ProductBarcode, CatalogBarcodeDto>(
                        dbContext, variant.Barcodes, cancellationToken, extra: _ => new Dictionary<string, object?>
                        {
                            ["ProductVariantId"] = variant.Id
                        });

                    applied += await UpsertAsync<ProductComponent, CatalogProductComponentDto>(
                        dbContext, variant.Components, cancellationToken, extra: _ => new Dictionary<string, object?>
                        {
                            ["ProductVariantId"] = variant.Id
                        });

                    applied += await UpsertAvailabilityAsync(dbContext, variant, organizationUnitId, cancellationToken);
                }
            }

            applied += await UpsertAsync<Department, CatalogDepartmentDto>(
                dbContext, snapshot.Departments, cancellationToken);

            applied += await ApplyModifierGroupsAsync(
                dbContext, snapshot, organizationUnitId, cancellationToken);

            applied += await ApplyMenusAsync(dbContext, snapshot, organizationUnitId, cancellationToken);
            applied += await ApplyCampaignsAsync(dbContext, snapshot, organizationUnitId, cancellationToken);
            applied += await ApplyTablesAsync(snapshot, organizationUnitId, cancellationToken);

            // Kutunun tanımadığı enum değeri olduğu gibi yazıldı; kaydı yalnız sayılır. O değeri işleyen
            // kod yalnız o kayıtta hata verebilir, diğer kayıtlar etkilenmez.
            _channelStatus.AddUnknownEnumRecords(
                BranchBoxChannel.Catalog,
                UnknownEnumCounter.CountRecordsWithUnknownEnum(
                    snapshot.Categories.Cast<object>()
                        .Concat(snapshot.Products)
                        .Concat(snapshot.ModifierGroups)
                        .Concat(snapshot.Menus)
                        .Concat(snapshot.Campaigns)
                        .Concat(snapshot.Departments)
                        .Concat(snapshot.Tables)));

            return applied;
        }

        /* ========================================
         * MODİFİYE GRUPLARI
         * ======================================== */

        private static async Task<int> ApplyModifierGroupsAsync(
            IProductDbContext dbContext,
            CatalogSnapshotDto snapshot,
            Guid organizationUnitId,
            CancellationToken cancellationToken)
        {
            var applied = 0;

            foreach (var group in snapshot.ModifierGroups)
            {
                applied += await UpsertOneAsync<ModifierGroup>(dbContext, group.Id, group, cancellationToken);

                foreach (var option in group.Options)
                {
                    var entry = await UpsertAndGetEntryAsync<ModifierOption>(
                        dbContext, option.Id, option, cancellationToken, extra: new Dictionary<string, object?>
                        {
                            ["ModifierGroupId"] = group.Id
                        });
                    applied++;

                    SetOwnedCollection(entry, nameof(ModifierOption.IngredientDeltas),
                        option.IngredientDeltas
                            .Select(delta => new ModifierIngredientDelta(
                                delta.IngredientDefinitionId,
                                delta.DeltaQuantity,
                                delta.UnitCode))
                            .ToList());

                    applied += await UpsertOptionAvailabilityAsync(
                        dbContext, option, organizationUnitId, cancellationToken);
                }
            }

            return applied;
        }

        /// <summary>
        /// Seçeneğin bu şubedeki uygunluğu ve ek ücreti. Varyant uygunluğuyla aynı gerekçe:
        /// kimlik snapshot'ta taşınmaz, <c>(SeçenekId, ŞubeId)</c> ikilisiyle tekildir.
        /// </summary>
        private static async Task<int> UpsertOptionAvailabilityAsync(
            IProductDbContext dbContext,
            CatalogModifierOptionDto option,
            Guid organizationUnitId,
            CancellationToken cancellationToken)
        {
            var set = dbContext.Set<ModifierOptionOrganizationUnit>();

            var existing = set.Local.FirstOrDefault(x => x.ModifierOptionId == option.Id)
                ?? await set.FirstOrDefaultAsync(x => x.ModifierOptionId == option.Id, cancellationToken);

            if (existing == null)
            {
                var created = (ModifierOptionOrganizationUnit)Activator.CreateInstance(
                    typeof(ModifierOptionOrganizationUnit), nonPublic: true)!;

                var entry = dbContext.Entry(created);
                entry.Property("Id").CurrentValue = Guid.NewGuid();
                entry.Property(nameof(ModifierOptionOrganizationUnit.ModifierOptionId)).CurrentValue = option.Id;
                entry.Property(nameof(ModifierOptionOrganizationUnit.OrganizationUnitId)).CurrentValue =
                    organizationUnitId;
                entry.Property(nameof(ModifierOptionOrganizationUnit.IsAvailableForSale)).CurrentValue =
                    option.IsAvailableForSale;
                entry.Property(nameof(ModifierOptionOrganizationUnit.ExtraCharge)).CurrentValue =
                    option.ExtraCharge;

                await set.AddAsync(created, cancellationToken);
            }
            else
            {
                var entry = dbContext.Entry(existing);
                entry.Property(nameof(ModifierOptionOrganizationUnit.IsAvailableForSale)).CurrentValue =
                    option.IsAvailableForSale;
                entry.Property(nameof(ModifierOptionOrganizationUnit.ExtraCharge)).CurrentValue =
                    option.ExtraCharge;
            }

            return 1;
        }

        /* ========================================
         * MENÜLER
         * ======================================== */

        private static async Task<int> ApplyMenusAsync(
            IProductDbContext dbContext,
            CatalogSnapshotDto snapshot,
            Guid organizationUnitId,
            CancellationToken cancellationToken)
        {
            var applied = 0;

            foreach (var menu in snapshot.Menus)
            {
                var entry = await UpsertAndGetEntryAsync<Menu>(dbContext, menu.Id, menu, cancellationToken);
                applied++;

                SetOwnedCollection(entry, nameof(Menu.SalesChannels),
                    menu.SalesChannels.Select(c => new MenuSalesChannel(c)).ToList());

                // Menünün şube listesi snapshot'ta TAŞINMAZ: bulut zaten kutunun şubesine
                // daraltarak gönderiyor. Kutuda yine de yazılır, çünkü kutudaki menü sorguları
                // şube filtresinden geçer ve liste boş kalsaydı menü "tüm şubelerde geçerli"
                // sayılırdı - bu, bulutun kararını sessizce genişletmek olurdu.
                SetOwnedCollection(entry, nameof(Menu.OrganizationUnits),
                    new List<MenuOrganizationUnit> { new(Guid.NewGuid(), organizationUnitId) });

                foreach (var item in menu.Items)
                {
                    applied += await UpsertOneAsync<MenuItem>(
                        dbContext, item.Id, item, cancellationToken, extra: new Dictionary<string, object?>
                        {
                            ["MenuId"] = menu.Id
                        });
                }
            }

            return applied;
        }

        /* ========================================
         * KAMPANYALAR
         * ======================================== */

        private static async Task<int> ApplyCampaignsAsync(
            IProductDbContext dbContext,
            CatalogSnapshotDto snapshot,
            Guid organizationUnitId,
            CancellationToken cancellationToken)
        {
            var applied = 0;

            foreach (var campaign in snapshot.Campaigns)
            {
                var entry = await UpsertAndGetEntryAsync<Campaign>(
                    dbContext, campaign.Id, campaign, cancellationToken);
                applied++;

                SetOwnedCollection(entry, nameof(Campaign.SalesChannels),
                    campaign.SalesChannels.Select(c => new CampaignSalesChannel(c)).ToList());

                SetOwnedCollection(entry, nameof(Campaign.ProductVariants),
                    campaign.ProductVariantIds.Select(id => new CampaignProductVariant(Guid.NewGuid(), id)).ToList());

                SetOwnedCollection(entry, nameof(Campaign.Categories),
                    campaign.CategoryIds.Select(id => new CampaignCategory(Guid.NewGuid(), id)).ToList());

                SetOwnedCollection(entry, nameof(Campaign.Menus),
                    campaign.MenuIds.Select(id => new CampaignMenu(Guid.NewGuid(), id)).ToList());

                SetOwnedCollection(entry, nameof(Campaign.OrganizationUnits),
                    new List<CampaignOrganizationUnit> { new(Guid.NewGuid(), organizationUnitId) });
            }

            return applied;
        }

        /* ========================================
         * MASALAR
         * ======================================== */

        private async Task<int> ApplyTablesAsync(
            CatalogSnapshotDto snapshot,
            Guid organizationUnitId,
            CancellationToken cancellationToken)
        {
            if (snapshot.Tables.Count == 0)
            {
                return 0;
            }

            var dbContext = await _orderDbContextProvider.GetDbContextAsync();
            var set = dbContext.Set<Table>();
            var applied = 0;

            foreach (var table in snapshot.Tables)
            {
                var existing = await set.FindAsync(new object?[] { table.Id }, cancellationToken);

                if (existing == null)
                {
                    var created = (Table)Activator.CreateInstance(typeof(Table), nonPublic: true)!;
                    var entry = dbContext.Entry(created);

                    entry.CurrentValues.SetValues(table);
                    entry.Property("Id").CurrentValue = table.Id;
                    entry.Property(nameof(Table.OrganizationUnitId)).CurrentValue = organizationUnitId;

                    await set.AddAsync(created, cancellationToken);
                }
                else
                {
                    // IsOccupied snapshot'ta yok ve DTO'da bulunmadığı için SetValues onu
                    // ELLEMEZ: masanın dolu olup olmadığı şubenin kendi anlık durumudur.
                    dbContext.Entry(existing).CurrentValues.SetValues(table);
                }

                applied++;
            }

            return applied;
        }

        /// <summary>
        /// Owned koleksiyonu buluttan gelenle DEĞİŞTİRİR. Koleksiyonun setter'ı private olduğu
        /// için EF'in navigation API'si üzerinden yazılır; liste henüz kurulmamışsa (yeni entity)
        /// oluşturulur.
        ///
        /// Birleştirme değil değiştirme yapılır: owned satırların kendi kimliği bulutta ve kutuda
        /// farklıdır (ilişki tabloları audit taşımaz), bu yüzden "hangisi hangisi"
        /// eşleştirmesi anlamsızdır. Kök zaten bütün olarak geldiği için doğru olan, çocukları
        /// bütün olarak yenilemektir.
        /// </summary>
        private static void SetOwnedCollection<TChild>(
            Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry,
            string navigationName,
            List<TChild> items)
            where TChild : class
        {
            var navigation = entry.Navigation(navigationName);

            if (navigation.CurrentValue is not IList<TChild> list)
            {
                navigation.CurrentValue = items;
                return;
            }

            list.Clear();

            foreach (var item in items)
            {
                list.Add(item);
            }
        }

        /// <summary>
        /// Varyantın bu ŞUBEDEKİ satış uygunluğu. Snapshot'ta düz bir bayrak olarak gelir çünkü
        /// bulut zaten kutunun şubesine daraltarak gönderir; kutuda ise ayrı bir satırdır.
        ///
        /// Satırın kimliği snapshot'ta taşınmaz ve taşınmamalıdır: kayıt <c>(VariantId, ŞubeId)</c>
        /// ikilisiyle tekildir, kutu onu kendi kimliğiyle üretebilir. Bulutun ürettiği bir Id'yi
        /// taşımak, aynı mantıksal satırın iki tarafta iki farklı kimlikle var olmasına ve
        /// mükerrer kayda açık kapı bırakırdı.
        /// </summary>
        private static async Task<int> UpsertAvailabilityAsync(
            IProductDbContext dbContext,
            CatalogProductVariantDto variant,
            Guid organizationUnitId,
            CancellationToken cancellationToken)
        {
            var set = dbContext.Set<ProductOrganizationUnit>();

            // ÖNCE change tracker'a bakılır: aynı iş biriminde daha önce eklenmiş ama henüz
            // kaydedilmemiş satır veritabanı sorgusunda GÖRÜNMEZ ve ikinci bir kayıt üretilirdi.
            // Id ile arayan yerlerde bu sorun yok çünkü EF'in Find'ı zaten local'e de bakar.
            var existing = set.Local.FirstOrDefault(x => x.ProductVariantId == variant.Id)
                ?? await set.FirstOrDefaultAsync(x => x.ProductVariantId == variant.Id, cancellationToken);

            if (existing == null)
            {
                var created = (ProductOrganizationUnit)Activator.CreateInstance(
                    typeof(ProductOrganizationUnit), nonPublic: true)!;

                var entry = dbContext.Entry(created);
                entry.Property("Id").CurrentValue = Guid.NewGuid();
                entry.Property(nameof(ProductOrganizationUnit.ProductVariantId)).CurrentValue = variant.Id;
                entry.Property(nameof(ProductOrganizationUnit.IsAvailableForSale)).CurrentValue =
                    variant.IsAvailableForSale;
                // Şube açıkça yazılır: bu satırın hangi şubeye ait olduğu, bir interceptor'ın
                // doldurmasına bırakılamayacak kadar merkezî bir bilgi.
                entry.Property(nameof(ProductOrganizationUnit.OrganizationUnitId)).CurrentValue =
                    organizationUnitId;

                await set.AddAsync(created, cancellationToken);
            }
            else
            {
                dbContext.Entry(existing)
                    .Property(nameof(ProductOrganizationUnit.IsAvailableForSale))
                    .CurrentValue = variant.IsAvailableForSale;
            }

            return 1;
        }

        /* ========================================
         * GENEL UPSERT
         * ======================================== */

        private static async Task<int> UpsertAsync<TEntity, TDto>(
            IProductDbContext dbContext,
            IReadOnlyCollection<TDto> rows,
            CancellationToken cancellationToken,
            Func<TDto, Dictionary<string, object?>>? extra = null)
            where TEntity : class
            where TDto : CatalogRecordDto
        {
            var applied = 0;

            foreach (var row in rows)
            {
                applied += await UpsertOneAsync<TEntity>(
                    dbContext, row.Id, row, cancellationToken, extra?.Invoke(row));
            }

            return applied;
        }

        /// <summary>
        /// Tek kaydı yazar. Varsa günceller, yoksa oluşturur.
        ///
        /// <para>
        /// Yeni kayıt EF'in yolundan (parametresiz korumalı ctor) üretilir; domain ctor'u çağrılmaz.
        /// Alanlar <c>CurrentValues.SetValues</c> ile aktarılır: DTO'da olmayanlar (ör. şubenin kendi
        /// durumu) KORUNUR, buluttan inen katalog kutunun yerel durumunu ezmez.
        /// </para>
        ///
        /// <para>
        /// Silinen kayıt fiziksel olarak KALDIRILMAZ, <c>IsDeleted</c> yazılır: açık adisyondaki satır
        /// silinmiş bir varyanta işaret ediyor olabilir.
        /// </para>
        /// </summary>
        private static async Task<int> UpsertOneAsync<TEntity>(
            IProductDbContext dbContext,
            Guid id,
            object dto,
            CancellationToken cancellationToken,
            Dictionary<string, object?>? extra = null)
            where TEntity : class
        {
            await UpsertAndGetEntryAsync<TEntity>(dbContext, id, dto, cancellationToken, extra);

            return 1;
        }

        /// <summary>
        /// <see cref="UpsertOneAsync{TEntity}"/> ile aynı iş; owned koleksiyonu da yazılacak
        /// aggregate'ler için entry'yi geri verir.
        /// </summary>
        private static async Task<Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry>
            UpsertAndGetEntryAsync<TEntity>(
                IProductDbContext dbContext,
                Guid id,
                object dto,
                CancellationToken cancellationToken,
                Dictionary<string, object?>? extra = null)
            where TEntity : class
        {
            var set = dbContext.Set<TEntity>();

            var entity = await set.FindAsync(new object?[] { id }, cancellationToken);

            if (entity == null)
            {
                entity = (TEntity)Activator.CreateInstance(typeof(TEntity), nonPublic: true)!;

                var newEntry = dbContext.Entry(entity);
                newEntry.CurrentValues.SetValues(dto);
                ApplyExtra(newEntry, extra);
                newEntry.Property("Id").CurrentValue = id;

                await set.AddAsync(entity, cancellationToken);

                return newEntry;
            }

            var entry = dbContext.Entry(entity);
            entry.CurrentValues.SetValues(dto);
            ApplyExtra(entry, extra);

            return entry;
        }

        private static void ApplyExtra(
            Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry,
            Dictionary<string, object?>? extra)
        {
            if (extra == null)
            {
                return;
            }

            foreach (var pair in extra)
            {
                entry.Property(pair.Key).CurrentValue = pair.Value;
            }
        }
    }
}
