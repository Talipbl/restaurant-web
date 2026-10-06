using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Restaurant.Order.Entities;
using Restaurant.Products.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using Restaurant.Sync.Application.ChangeFeed;
using Restaurant.Sync.ChangeFeed;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Settings;

namespace Restaurant.Sync.Application.Services
{
    /// <summary>
    /// bkz. REST-296 - kutuya katalog anlık görüntüsü veren servis.
    ///
    /// <para>
    /// <b>Delta neye dayanıyor:</b> her kaydın <c>LastModificationTime</c>'ı (hiç güncellenmemiş
    /// kayıtta bu alan NULL'dır, o yüzden <c>CreationTime</c>'a düşülür). Bu seçimin bilinen iki
    /// zayıflığı var ve ikisi de burada karşılanıyor: aynı tick'te yazılan kayıtların sayfa
    /// sınırında kaybolması ve saatin geriye sıçraması. Çare, <see cref="OverlapWindow"/> kadar
    /// geriye alınmış bir pencereyle sorgulamak - kutu tarafındaki uygulama upsert olduğu için
    /// fazladan gelen kayıt zararsızdır, eksik gelen kayıt ise yanlış fiyattır.
    /// </para>
    ///
    /// <para>
    /// <b>Delta birimi aggregate root'tur.</b> <c>CampaignProductVariant</c>, <c>MenuOrganizationUnit</c>
    /// gibi ilişki tabloları audit alanı taşımıyor - "ne zaman değişti" sorusuna cevap veremezler
    /// (EF tarafında <c>OwnsMany</c> ile kökün parçası olarak map'lenmişler). Bu yüzden kök
    /// değiştiğinde çocukları da bütün olarak gönderilir. Bunun karşılığında üst katmanda bir
    /// sorumluluk doğar: bir kampanyanın YALNIZCA ilişkisi değiştiğinde kökün
    /// <c>LastModificationTime</c>'ı da güncellenmelidir, yoksa değişiklik kutuya hiç gitmez.
    /// </para>
    /// </summary>
    [DisableAuditing]
    public class CatalogSyncAppService : AppService, ICatalogSyncAppService
    {
        /// <summary>
        /// <c>since</c> damgasının geriye alındığı pay. Küçük saat kaymalarını ve aynı tick'teki
        /// yazımları massetmek için; upsert idempotent olduğundan fazladan gelen kayıt zararsız.
        /// </summary>
        public static readonly TimeSpan OverlapWindow = TimeSpan.FromSeconds(5);

        /// <summary>
        /// Tur başına aggregate başına azami kayıt. Sınıra takılırsa <c>HasMore</c> döner ve kutu
        /// <c>Version</c>'ı ilerletip hemen tekrar çağırır; sürüm her turda büyüdüğü için döngü
        /// sonludur.
        /// </summary>
        public const int MaxRecordsPerAggregate = 2000;

        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly BranchBoxManager _boxManager;
        private readonly IRepository<Product, Guid> _productRepository;
        private readonly IRepository<ProductVariant, Guid> _variantRepository;
        private readonly IRepository<ProductVariantPrice, Guid> _priceRepository;
        private readonly IRepository<ProductBarcode, Guid> _barcodeRepository;
        private readonly IRepository<ProductOrganizationUnit, Guid> _productOuRepository;
        private readonly IRepository<ProductComponent, Guid> _componentRepository;
        private readonly IRepository<ProductModifierGroupAssignment, Guid> _assignmentRepository;
        private readonly IRepository<ProductCategory, Guid> _categoryRepository;
        private readonly IRepository<ModifierGroup, Guid> _modifierGroupRepository;
        private readonly IRepository<ModifierOption, Guid> _modifierOptionRepository;
        private readonly IRepository<ModifierOptionOrganizationUnit, Guid> _modifierOptionOuRepository;
        private readonly IRepository<Menu, Guid> _menuRepository;
        private readonly IRepository<MenuItem, Guid> _menuItemRepository;
        private readonly IRepository<Campaign, Guid> _campaignRepository;
        private readonly IRepository<Department, Guid> _departmentRepository;
        private readonly IRepository<Table, Guid> _tableRepository;
        private readonly IDataFilter _dataFilter;
        private readonly ICurrentTenant _currentTenant;
        private readonly SyncChangeFeedReader _changeFeed;
        private readonly ISettingProvider _settings;

        public CatalogSyncAppService(
            IRepository<BranchBox, Guid> boxRepository,
            BranchBoxManager boxManager,
            IRepository<Product, Guid> productRepository,
            IRepository<ProductVariant, Guid> variantRepository,
            IRepository<ProductVariantPrice, Guid> priceRepository,
            IRepository<ProductBarcode, Guid> barcodeRepository,
            IRepository<ProductOrganizationUnit, Guid> productOuRepository,
            IRepository<ProductComponent, Guid> componentRepository,
            IRepository<ProductModifierGroupAssignment, Guid> assignmentRepository,
            IRepository<ProductCategory, Guid> categoryRepository,
            IRepository<ModifierGroup, Guid> modifierGroupRepository,
            IRepository<ModifierOption, Guid> modifierOptionRepository,
            IRepository<ModifierOptionOrganizationUnit, Guid> modifierOptionOuRepository,
            IRepository<Menu, Guid> menuRepository,
            IRepository<MenuItem, Guid> menuItemRepository,
            IRepository<Campaign, Guid> campaignRepository,
            IRepository<Department, Guid> departmentRepository,
            IRepository<Table, Guid> tableRepository,
            IDataFilter dataFilter,
            ICurrentTenant currentTenant,
            SyncChangeFeedReader changeFeed,
            ISettingProvider settings)
        {
            _boxRepository = boxRepository;
            _boxManager = boxManager;
            _productRepository = productRepository;
            _variantRepository = variantRepository;
            _priceRepository = priceRepository;
            _barcodeRepository = barcodeRepository;
            _productOuRepository = productOuRepository;
            _componentRepository = componentRepository;
            _assignmentRepository = assignmentRepository;
            _categoryRepository = categoryRepository;
            _modifierGroupRepository = modifierGroupRepository;
            _modifierOptionRepository = modifierOptionRepository;
            _modifierOptionOuRepository = modifierOptionOuRepository;
            _menuRepository = menuRepository;
            _menuItemRepository = menuItemRepository;
            _campaignRepository = campaignRepository;
            _departmentRepository = departmentRepository;
            _tableRepository = tableRepository;
            _dataFilter = dataFilter;
            _currentTenant = currentTenant;
            _changeFeed = changeFeed;
            _settings = settings;
        }

        /// <summary>
        /// Kutu tanınmıyorsa veya iptal edilmişse istisna DEĞİL, boş bir snapshot döner: kutu
        /// "ulaşamıyorum" ile "tanınmıyorum" durumlarını ayırt edebilmelidir (bkz. ADR.md → revoke).
        /// </summary>
        [AllowAnonymous]
        public async Task<CatalogSnapshotDto> GetCatalogAsync(CatalogSyncRequestDto input)
        {
            // Kutu isteği hiçbir şube bağlamı taşımaz; kaydı bulmak için şube filtresi kapatılır.
            // Kapsam daraltması sonra, kutunun KENDİ şubesiyle yeniden kurulur.
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxRepository.FindAsync(input.BoxId);

                if (box == null)
                {
                    return NotAccepted(isRevoked: false);
                }

                if (box.Status == BranchBoxStatus.Revoked)
                {
                    return NotAccepted(isRevoked: true);
                }

                // bkz. REST-331 - seviye AÇIKÇA Connectable: katalog pakete girmez ve bootstrap
                // orkestratörü onu Ready'den ÖNCE sonuna kadar koşturur (kimlik kanalıyla aynı
                // sebep, bkz. IdentitySyncAppService). Varsayılan (Active) seviyesiyle Enrolled
                // kutu kataloğu hiç alamıyor, bulut da Sync:Bootstrap:CatalogIncomplete diyerek
                // aktarımı reddediyordu: bootstrap bayrağı açıkken kutu asla Ready olamazdı.
                // Katalog salt okunur bir akıştır; yazma otoritesi vermez.
                if (!await _boxManager.ValidateCredentialAsync(
                        input.BoxId, input.Credential, BranchBoxAccessLevel.Connectable))
                {
                    return NotAccepted(isRevoked: false);
                }

                // Kiracı da kutunun kaydından gelir; istekte taşınsaydı çalınmış bir sır başka
                // kiracının kataloğunu açardı.
                using (_currentTenant.Change(box.TenantId))
                {
                    if (await _settings.GetAsync<bool>(SyncSettings.CatalogChangeFeedEnabled))
                    {
                        return await BuildFeedSnapshotAsync(box, input);
                    }
                    return await BuildSnapshotAsync(box.OrganizationUnitId, input.Since);
                }
            }
        }

        private async Task<CatalogSnapshotDto> BuildFeedSnapshotAsync(
            BranchBox box, CatalogSyncRequestDto input)
        {
            var page = await _changeFeed.ReadAsync(box.TenantId, box.OrganizationUnitId, box.Id,
                SyncChangeFeedChannel.Catalog, input.FeedGeneration, input.AfterSequence);

            if (page.IsFullSnapshot)
            {
                var full = await BuildSnapshotAsync(box.OrganizationUnitId, since: null, unbounded: true);
                ApplyFeedMetadata(full, page);
                return full;
            }

            var snapshot = new CatalogSnapshotDto
            {
                Accepted = true,
                ServerTime = Clock.Now,
                Version = Clock.Now,
                IsFullSnapshot = false
            };

            using (_dataFilter.Disable<ISoftDelete>())
            {
                var categoryIds = Ids(page, SyncChangeFeedProjectionKinds.Category);
                var departmentIds = Ids(page, SyncChangeFeedProjectionKinds.Department);
                var tableIds = Ids(page, SyncChangeFeedProjectionKinds.Table);
                var modifierGroupIds = Ids(page, SyncChangeFeedProjectionKinds.ModifierGroup);
                var productIds = Ids(page, SyncChangeFeedProjectionKinds.Product);
                var variantIds = Ids(page, SyncChangeFeedProjectionKinds.ProductVariant);
                var optionIds = Ids(page, SyncChangeFeedProjectionKinds.ModifierOption);
                var menuIds = Ids(page, SyncChangeFeedProjectionKinds.Menu);
                var campaignIds = Ids(page, SyncChangeFeedProjectionKinds.Campaign);

                if (variantIds.Count > 0)
                {
                    var variants = await _variantRepository.GetQueryableAsync();
                    productIds.UnionWith(await variants.Where(x => variantIds.Contains(x.Id))
                        .Select(x => x.ProductId).ToListAsync());
                }

                if (optionIds.Count > 0)
                {
                    var options = await _modifierOptionRepository.GetQueryableAsync();
                    modifierGroupIds.UnionWith(await options.Where(x => optionIds.Contains(x.Id))
                        .Select(x => x.ModifierGroupId).ToListAsync());
                }

                var stamps = new List<DateTime>();
                snapshot.Products = await LoadProductsAsync(box.OrganizationUnitId, null, stamps, productIds);

                // Yeni bir ürün kendisinden önce kutuda bulunması gereken bağımlılıkları da taşır.
                categoryIds.UnionWith(snapshot.Products.Select(x => x.CategoryId));
                departmentIds.UnionWith(snapshot.Products.SelectMany(x => x.Variants)
                    .Where(x => x.DepartmentId.HasValue).Select(x => x.DepartmentId!.Value));
                modifierGroupIds.UnionWith(snapshot.Products.SelectMany(x => x.ModifierGroups)
                    .Select(x => x.ModifierGroupId));

                snapshot.Categories = await LoadCategoriesAsync(null, stamps, categoryIds);
                snapshot.Departments = await LoadDepartmentsAsync(box.OrganizationUnitId, null, stamps, departmentIds);
                snapshot.Tables = await LoadTablesAsync(box.OrganizationUnitId, null, stamps, tableIds);
                snapshot.ModifierGroups = await LoadModifierGroupsAsync(box.OrganizationUnitId, null, stamps, modifierGroupIds);
                snapshot.Menus = await LoadMenusAsync(box.OrganizationUnitId, null, stamps, menuIds);
                snapshot.Campaigns = await LoadCampaignsAsync(box.OrganizationUnitId, null, stamps, campaignIds);

                AddMissingTombstones(menuIds, snapshot.Menus, id => new CatalogMenuDto { Id = id, IsDeleted = true });
                AddMissingTombstones(campaignIds, snapshot.Campaigns, id => new CatalogCampaignDto { Id = id, IsDeleted = true });
                AddMissingTombstones(departmentIds, snapshot.Departments, id => new CatalogDepartmentDto { Id = id, IsDeleted = true });
                AddMissingTombstones(tableIds, snapshot.Tables, id => new CatalogTableDto { Id = id, IsDeleted = true });
            }

            ApplyFeedMetadata(snapshot, page);
            return snapshot;
        }

        private static HashSet<Guid> Ids(SyncChangeFeedPage page, string kind) =>
            page.Entries.Where(x => x.ProjectionKind == kind).Select(x => x.ProjectionId).ToHashSet();

        private static void AddMissingTombstones<T>(IEnumerable<Guid> expectedIds, List<T> rows,
            Func<Guid, T> factory) where T : CatalogRecordDto
        {
            var existing = rows.Select(x => x.Id).ToHashSet();
            rows.AddRange(expectedIds.Where(id => !existing.Contains(id)).Select(factory));
        }

        private static void ApplyFeedMetadata(CatalogSnapshotDto snapshot, SyncChangeFeedPage page)
        {
            snapshot.UsesChangeFeed = true;
            snapshot.FeedGeneration = page.Generation;
            snapshot.FromSequence = page.Entries.Count == 0 ? page.ToSequence : page.Entries[0].Sequence;
            snapshot.ToSequence = page.ToSequence;
            snapshot.MinAvailableSequence = page.MinAvailableSequence;
            snapshot.ResetRequired = page.ResetRequired;
            snapshot.HasMore = page.HasMore;
            snapshot.Changes = page.Entries.Select(x => new SyncChangeFeedEnvelopeDto
            {
                Id = x.Id,
                Sequence = x.Sequence,
                ProjectionKind = x.ProjectionKind,
                ProjectionId = x.ProjectionId,
                Operation = x.Operation,
                OccurredAt = x.OccurredAt
            }).ToList();
        }

        private async Task<CatalogSnapshotDto> BuildSnapshotAsync(
            Guid organizationUnitId, DateTime? since, bool unbounded = false)
        {
            var effectiveSince = since?.Subtract(OverlapWindow);

            var snapshot = new CatalogSnapshotDto
            {
                Accepted = true,
                IsRevoked = false,
                ServerTime = Clock.Now,
                IsFullSnapshot = since == null
            };

            // Silinmiş kayıtlar da delta'ya GİRMEK ZORUNDA: soft delete bir UPDATE'tir ve kutu
            // silmeyi ancak böyle öğrenir. Filtre açık kalsaydı merkezde kaldırılan bir kampanya
            // şubede sonsuza dek uygulanmaya devam ederdi.
            using (_dataFilter.Disable<ISoftDelete>())
            {
                var stamps = new List<DateTime>();

                snapshot.Categories = await LoadCategoriesAsync(effectiveSince, stamps, unbounded: unbounded);
                snapshot.Departments = await LoadDepartmentsAsync(organizationUnitId, effectiveSince, stamps, unbounded: unbounded);
                snapshot.Tables = await LoadTablesAsync(organizationUnitId, effectiveSince, stamps, unbounded: unbounded);
                snapshot.ModifierGroups = await LoadModifierGroupsAsync(organizationUnitId, effectiveSince, stamps, unbounded: unbounded);
                snapshot.Products = await LoadProductsAsync(organizationUnitId, effectiveSince, stamps, unbounded: unbounded);
                snapshot.Menus = await LoadMenusAsync(organizationUnitId, effectiveSince, stamps, unbounded: unbounded);
                snapshot.Campaigns = await LoadCampaignsAsync(organizationUnitId, effectiveSince, stamps, unbounded: unbounded);

                snapshot.HasMore = !unbounded && (
                    snapshot.Categories.Count >= MaxRecordsPerAggregate ||
                    snapshot.Departments.Count >= MaxRecordsPerAggregate ||
                    snapshot.Tables.Count >= MaxRecordsPerAggregate ||
                    snapshot.ModifierGroups.Count >= MaxRecordsPerAggregate ||
                    snapshot.Products.Count >= MaxRecordsPerAggregate ||
                    snapshot.Menus.Count >= MaxRecordsPerAggregate ||
                    snapshot.Campaigns.Count >= MaxRecordsPerAggregate);

                // Sürüm, DÖNEN kayıtların en büyük damgasıdır; hiç kayıt yoksa sunucu saati.
                // Her turda körlemesine sunucu saatini vermek, bu turda henüz commit edilmemiş
                // bir yazımı atlamaya yol açardı - sürüm ancak fiilen görülen veriye kadar
                // ilerlemeli.
                snapshot.Version = stamps.Count > 0 ? stamps.Max() : snapshot.ServerTime;
            }

            return snapshot;
        }

        /* ========================================
         * AGGREGATE YÜKLEYİCİLERİ
         * ======================================== */

        private async Task<List<CatalogCategoryDto>> LoadCategoriesAsync(
            DateTime? since, List<DateTime> stamps, IReadOnlyCollection<Guid>? ids = null,
            bool unbounded = false)
        {
            var query = await _categoryRepository.GetQueryableAsync();
            if (ids != null) query = query.Where(x => ids.Contains(x.Id));
            var rows = await TakeChangedAsync(query, since, unbounded);

            Collect(rows, stamps);

            return rows.Select(c => new CatalogCategoryDto
            {
                Id = c.Id,
                IsDeleted = c.IsDeleted,
                Name = c.Name,
                Code = c.Code,
                ParentCategoryId = c.ParentCategoryId,
                ColorCode = c.ColorCode,
                IsActive = c.IsActive,
                DisplayOrder = c.DisplayOrder,
                TaxRate = c.TaxRate
            }).ToList();
        }

        private async Task<List<CatalogDepartmentDto>> LoadDepartmentsAsync(
            Guid organizationUnitId, DateTime? since, List<DateTime> stamps, IReadOnlyCollection<Guid>? ids = null,
            bool unbounded = false)
        {
            var query = await _departmentRepository.GetQueryableAsync();
            if (ids != null) query = query.Where(x => ids.Contains(x.Id));
            var rows = await TakeChangedAsync(
                query.Where(d => d.OrganizationUnitId == organizationUnitId), since, unbounded);

            Collect(rows, stamps);

            return rows.Select(d => new CatalogDepartmentDto
            {
                Id = d.Id,
                IsDeleted = d.IsDeleted,
                Name = d.Name,
                IsActive = d.IsActive,
                DisplayOrder = d.DisplayOrder
            }).ToList();
        }

        private async Task<List<CatalogTableDto>> LoadTablesAsync(
            Guid organizationUnitId, DateTime? since, List<DateTime> stamps, IReadOnlyCollection<Guid>? ids = null,
            bool unbounded = false)
        {
            var query = await _tableRepository.GetQueryableAsync();
            if (ids != null) query = query.Where(x => ids.Contains(x.Id));
            var rows = await TakeChangedAsync(
                query.Where(t => t.OrganizationUnitId == organizationUnitId), since, unbounded);

            Collect(rows, stamps);

            // IsOccupied taşınmaz: masanın dolu olup olmadığı ŞUBENİN kendi anlık durumudur,
            // buluttan inen bir katalog bilgisi değil. İnseydi, kutudaki açık adisyonun durumunu
            // bulut ezerdi.
            return rows.Select(t => new CatalogTableDto
            {
                Id = t.Id,
                IsDeleted = t.IsDeleted,
                Number = t.Number,
                Zone = t.Zone
            }).ToList();
        }

        private async Task<List<CatalogModifierGroupDto>> LoadModifierGroupsAsync(
            Guid organizationUnitId, DateTime? since, List<DateTime> stamps, IReadOnlyCollection<Guid>? ids = null,
            bool unbounded = false)
        {
            var groupQuery = await _modifierGroupRepository.GetQueryableAsync();
            if (ids != null) groupQuery = groupQuery.Where(x => ids.Contains(x.Id));
            var groups = await TakeChangedAsync(groupQuery, since, unbounded);

            Collect(groups, stamps);

            if (groups.Count == 0)
            {
                return new List<CatalogModifierGroupDto>();
            }

            var groupIds = groups.Select(g => g.Id).ToList();

            var optionQuery = await _modifierOptionRepository.GetQueryableAsync();
            var options = await AsyncExecuter.ToListAsync(
                optionQuery.Where(o => groupIds.Contains(o.ModifierGroupId)));

            var optionIds = options.Select(o => o.Id).ToList();

            var optionOuQuery = await _modifierOptionOuRepository.GetQueryableAsync();
            var optionOus = await AsyncExecuter.ToListAsync(
                optionOuQuery.Where(x =>
                    optionIds.Contains(x.ModifierOptionId) && x.OrganizationUnitId == organizationUnitId));

            return groups.Select(g => new CatalogModifierGroupDto
            {
                Id = g.Id,
                IsDeleted = g.IsDeleted,
                Name = g.Name,
                Code = g.Code,
                IsRequired = g.IsRequired,
                SelectionType = g.SelectionType,
                DisplayOrder = g.DisplayOrder,
                IsActive = g.IsActive,
                Options = options
                    .Where(o => o.ModifierGroupId == g.Id)
                    .Select(o =>
                    {
                        var ou = optionOus.FirstOrDefault(x => x.ModifierOptionId == o.Id);

                        return new CatalogModifierOptionDto
                        {
                            Id = o.Id,
                            IsDeleted = o.IsDeleted,
                            Name = o.Name,
                            DisplayOrder = o.DisplayOrder,
                            // Şube kaydı yoksa seçenek o şubede satılmıyor demektir.
                            IsAvailableForSale = ou?.IsAvailableForSale ?? false,
                            ExtraCharge = ou?.ExtraCharge ?? 0m,
                            IngredientDeltas = o.IngredientDeltas
                                .Select(delta => new CatalogModifierIngredientDeltaDto
                                {
                                    IngredientDefinitionId = delta.IngredientDefinitionId,
                                    DeltaQuantity = delta.DeltaQuantity,
                                    UnitCode = delta.UnitCode
                                })
                                .ToList()
                        };
                    })
                    .ToList()
            }).ToList();
        }

        private async Task<List<CatalogProductDto>> LoadProductsAsync(
            Guid organizationUnitId, DateTime? since, List<DateTime> stamps, IReadOnlyCollection<Guid>? ids = null,
            bool unbounded = false)
        {
            var productQuery = await _productRepository.GetQueryableAsync();
            var variantQuery = await _variantRepository.GetQueryableAsync();
            var componentQuery = await _componentRepository.GetQueryableAsync();

            if (ids != null) productQuery = productQuery.Where(x => ids.Contains(x.Id));

            if (since.HasValue)
            {
                var sinceValue = since.Value;

                // Ürün, kendi satırı değişmese de alt kayıtlarından biri değişince deltaya girmeli:
                // kapsam değişiklik akışının yakaladığıyla AYNI (SyncChangeOutboxCaptureInterceptor)
                // ve ReplayCatalogGuard'ın katalog değişikliği saydığıyla tutarlı. Eskiden yalnız
                // bileşenlere bakılıyordu; varyant fiyatı, şube fiyatı, barkod ve şube satış durumu
                // kutuya hiç gitmiyordu (VM kurulum testi, 30 Eylül 2026: şubede satışa açılan
                // ürünler POS'a gelmedi). Fiyatın kutuya ulaşmaması ayrıca replay'de kalıcı
                // ResultMismatch demektir. Şubeye özel kayıtlar yalnız kutunun şubesi için sayılır.
                var changedPrices = await _priceRepository.GetQueryableAsync();
                var changedBarcodes = await _barcodeRepository.GetQueryableAsync();
                var changedAvailability = await _productOuRepository.GetQueryableAsync();
                var changedAssignments = await _assignmentRepository.GetQueryableAsync();

                var changedByVariant = variantQuery
                    .Where(v => (v.LastModificationTime ?? v.CreationTime) > sinceValue)
                    .Select(v => v.ProductId);
                var changedByComponent =
                    from component in componentQuery
                    join variant in variantQuery on component.ProductVariantId equals variant.Id
                    where (component.LastModificationTime ?? component.CreationTime) > sinceValue
                    select variant.ProductId;
                var changedByPrice =
                    from price in changedPrices
                    join variant in variantQuery on price.ProductVariantId equals variant.Id
                    where price.OrganizationUnitId == organizationUnitId
                          && (price.LastModificationTime ?? price.CreationTime) > sinceValue
                    select variant.ProductId;
                var changedByBarcode =
                    from barcode in changedBarcodes
                    join variant in variantQuery on barcode.ProductVariantId equals variant.Id
                    where (barcode.LastModificationTime ?? barcode.CreationTime) > sinceValue
                    select variant.ProductId;
                var changedByAvailability =
                    from productOu in changedAvailability
                    join variant in variantQuery on productOu.ProductVariantId equals variant.Id
                    where productOu.OrganizationUnitId == organizationUnitId
                          && (productOu.LastModificationTime ?? productOu.CreationTime) > sinceValue
                    select variant.ProductId;
                var changedByAssignment = changedAssignments
                    .Where(a => (a.LastModificationTime ?? a.CreationTime) > sinceValue)
                    .Select(a => a.ProductId);

                var changedProductIds = changedByVariant
                    .Concat(changedByComponent)
                    .Concat(changedByPrice)
                    .Concat(changedByBarcode)
                    .Concat(changedByAvailability)
                    .Concat(changedByAssignment);

                productQuery = productQuery.Where(product =>
                    (product.LastModificationTime ?? product.CreationTime) > sinceValue
                    || changedProductIds.Contains(product.Id));
            }

            var orderedProducts = productQuery.OrderBy(product => product.LastModificationTime ?? product.CreationTime);
            var products = await AsyncExecuter.ToListAsync(
                unbounded ? orderedProducts : orderedProducts.Take(MaxRecordsPerAggregate));

            Collect(products, stamps);

            if (products.Count == 0)
            {
                return new List<CatalogProductDto>();
            }

            var productIds = products.Select(p => p.Id).ToList();

            var variants = await AsyncExecuter.ToListAsync(
                variantQuery.Where(v => productIds.Contains(v.ProductId)));

            var variantIds = variants.Select(v => v.Id).ToList();

            var components = await AsyncExecuter.ToListAsync(
                componentQuery.Where(component => variantIds.Contains(component.ProductVariantId)));

            Collect(components, stamps);

            var priceQuery = await _priceRepository.GetQueryableAsync();
            var prices = await AsyncExecuter.ToListAsync(
                priceQuery.Where(p =>
                    variantIds.Contains(p.ProductVariantId) && p.OrganizationUnitId == organizationUnitId));

            var barcodeQuery = await _barcodeRepository.GetQueryableAsync();
            var barcodes = await AsyncExecuter.ToListAsync(
                barcodeQuery.Where(b => variantIds.Contains(b.ProductVariantId)));

            var productOuQuery = await _productOuRepository.GetQueryableAsync();
            var productOus = await AsyncExecuter.ToListAsync(
                productOuQuery.Where(x =>
                    variantIds.Contains(x.ProductVariantId) && x.OrganizationUnitId == organizationUnitId));

            var assignmentQuery = await _assignmentRepository.GetQueryableAsync();
            var assignments = await AsyncExecuter.ToListAsync(
                assignmentQuery.Where(a => productIds.Contains(a.ProductId)));

            // Ürünü deltaya sokan alt kayıtların damgası sürümü ilerletmeli; yoksa aynı değişiklik
            // her turda yeniden gönderilirdi (sürüm yalnız ürün satırlarının damgasına bakıyordu).
            Collect(variants, stamps);
            Collect(prices, stamps);
            Collect(barcodes, stamps);
            Collect(productOus, stamps);
            Collect(assignments, stamps);

            // Varyant kiracı genelindedir, departman şubenindir: varyant başka şubenin departmanını
            // gösterebilir. Kutuya yalnız kendi şubesinin departmanları iner (LoadDepartmentsAsync);
            // yabancı departman kimliği gitseydi kutu varyantı yazarken yabancı anahtar ihlaliyle
            // düşerdi ve ilk katalog senkronu hiç tamamlanmazdı (Merkez dışındaki her şube). Kutunun
            // şubesinde olmayan departman BOŞ gönderilir: ürün bu şubede departman yönlendirmesi
            // olmadan satılır, kutuya başka şubenin verisi girmez.
            var variantDepartmentIds = variants
                .Where(v => v.DepartmentId.HasValue)
                .Select(v => v.DepartmentId!.Value)
                .Distinct()
                .ToList();
            var branchDepartmentIds = variantDepartmentIds.Count == 0
                ? new HashSet<Guid>()
                : (await AsyncExecuter.ToListAsync(
                    (await _departmentRepository.GetQueryableAsync())
                    .Where(d => variantDepartmentIds.Contains(d.Id) && d.OrganizationUnitId == organizationUnitId)
                    .Select(d => d.Id))).ToHashSet();

            return products.Select(p => new CatalogProductDto
            {
                Id = p.Id,
                IsDeleted = p.IsDeleted,
                Name = p.Name,
                Code = p.Code,
                Description = p.Description,
                CategoryId = p.CategoryId,
                ImageUrl = p.ImageUrl,
                IsAvailableInMenu = p.IsAvailableInMenu,
                IsActive = p.IsActive,
                DisplayOrder = p.DisplayOrder,
                TaxRate = p.TaxRate,
                ModifierGroups = assignments
                    .Where(a => a.ProductId == p.Id)
                    .Select(a => new CatalogProductModifierGroupDto
                    {
                        Id = a.Id,
                        IsDeleted = a.IsDeleted,
                        ModifierGroupId = a.ModifierGroupId,
                        DisplayOrder = a.DisplayOrder
                    })
                    .ToList(),
                Variants = variants
                    .Where(v => v.ProductId == p.Id)
                    .Select(v =>
                    {
                        var ou = productOus.FirstOrDefault(x => x.ProductVariantId == v.Id);

                        return new CatalogProductVariantDto
                        {
                            Id = v.Id,
                            IsDeleted = v.IsDeleted,
                            Name = v.Name,
                            Code = v.Code,
                            Price = v.Price,
                            Currency = v.Currency,
                            Unit = v.Unit,
                            StockMode = v.StockMode,
                            StockIngredientDefinitionId = v.StockIngredientDefinitionId,
                            StockQuantity = v.StockQuantity,
                            StockUnitCode = v.StockUnitCode,
                            IsActive = v.IsActive,
                            DisplayOrder = v.DisplayOrder,
                            IsDefault = v.IsDefault,
                            DepartmentId = v.DepartmentId.HasValue && branchDepartmentIds.Contains(v.DepartmentId.Value)
                                ? v.DepartmentId
                                : null,
                            // Maliyet (Cost/Currency) ve reçete izi (SourceRecipeId) BİLEREK
                            // taşınmaz: maliyet verisinin şube ağına inmesi kapsam dışı
                            // (bkz. REST-296). Stok bağlantısı ise taşınır: kutu satışın stok
                            // tüketimini ve yeterlilik kontrolünü kendisi yapar (REST-341).
                            IsAvailableForSale = ou?.IsAvailableForSale ?? false,
                            Prices = prices
                                .Where(x => x.ProductVariantId == v.Id)
                                .Select(x => new CatalogVariantPriceDto
                                {
                                    Id = x.Id,
                                    IsDeleted = x.IsDeleted,
                                    SalesChannel = x.SalesChannel,
                                    Price = x.Price
                                })
                                .ToList(),
                            Barcodes = barcodes
                                .Where(x => x.ProductVariantId == v.Id)
                                .Select(x => new CatalogBarcodeDto
                                {
                                    Id = x.Id,
                                    IsDeleted = x.IsDeleted,
                                    Value = x.Value,
                                    NormalizedValue = x.NormalizedValue,
                                    Type = x.Type,
                                    UnitMultiplier = x.UnitMultiplier,
                                    IsPrimary = x.IsPrimary,
                                    IsActive = x.IsActive
                                })
                                .ToList(),
                            Components = components
                                .Where(component => component.ProductVariantId == v.Id)
                                .Select(component => new CatalogProductComponentDto
                                {
                                    Id = component.Id,
                                    IsDeleted = component.IsDeleted,
                                    ComponentProductVariantId = component.ComponentProductVariantId,
                                    Quantity = component.Quantity
                                })
                                .ToList()
                        };
                    })
                    .ToList()
            }).ToList();
        }

        private async Task<List<CatalogMenuDto>> LoadMenusAsync(
            Guid organizationUnitId, DateTime? since, List<DateTime> stamps, IReadOnlyCollection<Guid>? ids = null,
            bool unbounded = false)
        {
            // OrganizationUnits ve SalesChannels OwnsMany ile kökün parçası; Include gerekmez,
            // EF onları kökle birlikte getirir.
            var menuQuery = await _menuRepository.GetQueryableAsync();
            if (ids != null) menuQuery = menuQuery.Where(x => ids.Contains(x.Id));
            var menus = await TakeChangedAsync(menuQuery, since, unbounded);

            Collect(menus, stamps);

            // Şube daraltması bellekte: ilişki owned olduğu için sorgu zaten kökten yürüyor.
            // Şube listesi BOŞ olan menü tüm şubelerde geçerli sayılır.
            var visible = menus
                .Where(m => m.OrganizationUnits.Count == 0
                    || m.OrganizationUnits.Any(o => o.OrganizationUnitId == organizationUnitId))
                .ToList();

            if (visible.Count == 0)
            {
                return new List<CatalogMenuDto>();
            }

            var menuIds = visible.Select(m => m.Id).ToList();

            var itemQuery = await _menuItemRepository.GetQueryableAsync();
            var items = await AsyncExecuter.ToListAsync(
                itemQuery.Where(i => menuIds.Contains(i.MenuId)));

            return visible.Select(m => new CatalogMenuDto
            {
                Id = m.Id,
                IsDeleted = m.IsDeleted,
                Name = m.Name,
                Code = m.Code,
                StartTime = m.StartTime,
                EndTime = m.EndTime,
                ApplicableDays = m.ApplicableDays,
                IsActive = m.IsActive,
                DisplayOrder = m.DisplayOrder,
                SalesChannels = m.SalesChannels.Select(c => c.Channel).ToList(),
                Items = items
                    .Where(i => i.MenuId == m.Id)
                    .Select(i => new CatalogMenuItemDto
                    {
                        Id = i.Id,
                        IsDeleted = i.IsDeleted,
                        ProductVariantId = i.ProductVariantId,
                        DisplayOrder = i.DisplayOrder
                    })
                    .ToList()
            }).ToList();
        }

        private async Task<List<CatalogCampaignDto>> LoadCampaignsAsync(
            Guid organizationUnitId, DateTime? since, List<DateTime> stamps, IReadOnlyCollection<Guid>? ids = null,
            bool unbounded = false)
        {
            var query = await _campaignRepository.GetQueryableAsync();
            if (ids != null) query = query.Where(x => ids.Contains(x.Id));
            var campaigns = await TakeChangedAsync(query, since, unbounded);

            Collect(campaigns, stamps);

            return campaigns
                .Where(c => c.OrganizationUnits.Count == 0
                    || c.OrganizationUnits.Any(o => o.OrganizationUnitId == organizationUnitId))
                .Select(c => new CatalogCampaignDto
                {
                    Id = c.Id,
                    IsDeleted = c.IsDeleted,
                    Name = c.Name,
                    Code = c.Code,
                    DiscountType = c.DiscountType,
                    DiscountValue = c.DiscountValue,
                    StartTime = c.StartTime,
                    EndTime = c.EndTime,
                    ApplicableDays = c.ApplicableDays,
                    ValidFrom = c.ValidFrom,
                    ValidTo = c.ValidTo,
                    IsActive = c.IsActive,
                    DisplayOrder = c.DisplayOrder,
                    SalesChannels = c.SalesChannels.Select(x => x.Channel).ToList(),
                    ProductVariantIds = c.ProductVariants.Select(x => x.ProductVariantId).ToList(),
                    CategoryIds = c.Categories.Select(x => x.CategoryId).ToList(),
                    MenuIds = c.Menus.Select(x => x.MenuId).ToList()
                })
                .ToList();
        }

        /* ========================================
         * ORTAK DELTA MANTIĞI
         * ======================================== */

        /// <summary>
        /// Değişmiş kayıtları getirir. <c>LastModificationTime</c> hiç güncellenmemiş kayıtta
        /// NULL'dır; <c>CreationTime</c>'a düşmek şart, yoksa yeni eklenen hiçbir kayıt delta'ya
        /// girmez.
        ///
        /// Sıralama damgaya göre: aynı tick'te yazılmış kayıtlar arasında sayfa sınırı riski
        /// kalırsa <see cref="OverlapWindow"/> bir sonraki turda onları geri getirir.
        /// </summary>
        private async Task<List<TEntity>> TakeChangedAsync<TEntity>(
            IQueryable<TEntity> query, DateTime? since, bool unbounded = false)
            where TEntity : class, IHasCreationTime, IHasModificationTime
        {
            if (since.HasValue)
            {
                var sinceValue = since.Value;

                query = query.Where(e => (e.LastModificationTime ?? e.CreationTime) > sinceValue);
            }

            var ordered = query.OrderBy(e => e.LastModificationTime ?? e.CreationTime);
            return await AsyncExecuter.ToListAsync(
                unbounded ? ordered : ordered.Take(MaxRecordsPerAggregate));
        }

        private static void Collect<TEntity>(List<TEntity> rows, List<DateTime> stamps)
            where TEntity : IHasCreationTime, IHasModificationTime
        {
            foreach (var row in rows)
            {
                stamps.Add(row.LastModificationTime ?? row.CreationTime);
            }
        }

        private CatalogSnapshotDto NotAccepted(bool isRevoked)
        {
            return new CatalogSnapshotDto
            {
                Accepted = false,
                IsRevoked = isRevoked,
                ServerTime = Clock.Now,
                Version = default
            };
        }
    }
}
