using Restaurant.Order.Entities;
using Restaurant.Order.Repositories;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Products.Repositories;
using Restaurant.Products.Settings;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Authority;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Identity;
using Volo.Abp.Settings;

namespace Restaurant.Order.Services
{
    /// <summary>
    /// Order oluşturma, benzersiz sipariş numarası üretimi ve satır yaşam döngüsü (mutfağa
    /// gönderme, İkram/Zayi/İptal) koordinasyonunu yöneten domain servisi.
    /// Numara formatı: {Ön ek}-{ŞubeKodu}-{yyyyMMdd}{4 haneli rastgele kod} (ör. OR-00001-20260809A1B2).
    /// Bu sınıf saf domain katmanındadır - event publish etme sorumluluğu YOKTUR (Domain projesi
    /// Application.Contracts'a veya event bus paketine bağımlı değildir); hangi satırların
    /// mutfağa gittiğini/İkram-Zayi olduğunu geriye OrderLine listesi olarak döner, bu listeleri
    /// Etos'a çevirip yayınlamak OrderAppService'in işidir (bkz. REST-103/104/130/192).
    /// </summary>
    public class OrderManager : DomainService
    {
        private static readonly OrderLineStatus[] NonTerminalLineStatuses =
        {
            OrderLineStatus.New, OrderLineStatus.InKitchen, OrderLineStatus.Ready, OrderLineStatus.Delivered
        };

        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
        private readonly IRepository<ProductVariant, Guid> _productVariantRepository;
        private readonly IRepository<Product, Guid> _productRepository;
        private readonly IRepository<ProductCategory, Guid> _categoryRepository;
        private readonly IProductVariantPriceRepository _productVariantPriceRepository;
        private readonly IRepository<ModifierGroup, Guid> _modifierGroupRepository;
        private readonly IRepository<ModifierOption, Guid> _modifierOptionRepository;
        private readonly IRepository<ModifierOptionOrganizationUnit, Guid> _modifierOptionOrganizationUnitRepository;
        private readonly IRepository<ProductModifierGroupAssignment, Guid> _productModifierGroupAssignmentRepository;
        private readonly IRepository<Menu, Guid> _menuRepository;
        private readonly IRepository<MenuItem, Guid> _menuItemRepository;
        private readonly IRepository<Campaign, Guid> _campaignRepository;
        private readonly ITableRepository _tableRepository;
        private readonly IDataFilter _dataFilter;
        private readonly ISettingProvider _settingProvider;
        private readonly IBranchOperationGuard _branchOperationGuard;
        private readonly IBusinessDayGuard _businessDayGuard;
        private readonly IWriteAuthorityContext _writeAuthorityContext;
        private readonly ICurrentTerminal _currentTerminal;
        private readonly IOrderSequenceRepository _orderSequenceRepository;
        private readonly ICatalogVersionProvider _catalogVersionProvider;

        public OrderManager(
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            IRepository<ProductOrganizationUnit, Guid> productOrganizationUnitRepository,
            IRepository<ProductVariant, Guid> productVariantRepository,
            IRepository<Product, Guid> productRepository,
            IRepository<ProductCategory, Guid> categoryRepository,
            IProductVariantPriceRepository productVariantPriceRepository,
            IRepository<ModifierGroup, Guid> modifierGroupRepository,
            IRepository<ModifierOption, Guid> modifierOptionRepository,
            IRepository<ModifierOptionOrganizationUnit, Guid> modifierOptionOrganizationUnitRepository,
            IRepository<ProductModifierGroupAssignment, Guid> productModifierGroupAssignmentRepository,
            IRepository<Menu, Guid> menuRepository,
            IRepository<MenuItem, Guid> menuItemRepository,
            IRepository<Campaign, Guid> campaignRepository,
            ITableRepository tableRepository,
            IDataFilter dataFilter,
            ISettingProvider settingProvider,
            IBranchOperationGuard branchOperationGuard,
            IBusinessDayGuard businessDayGuard,
            IWriteAuthorityContext writeAuthorityContext,
            ICatalogVersionProvider catalogVersionProvider,
            ICurrentTerminal currentTerminal,
            IOrderSequenceRepository orderSequenceRepository)
        {
            _organizationUnitRepository = organizationUnitRepository;
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _productVariantRepository = productVariantRepository;
            _productRepository = productRepository;
            _categoryRepository = categoryRepository;
            _productVariantPriceRepository = productVariantPriceRepository;
            _modifierGroupRepository = modifierGroupRepository;
            _modifierOptionRepository = modifierOptionRepository;
            _modifierOptionOrganizationUnitRepository = modifierOptionOrganizationUnitRepository;
            _productModifierGroupAssignmentRepository = productModifierGroupAssignmentRepository;
            _menuRepository = menuRepository;
            _menuItemRepository = menuItemRepository;
            _campaignRepository = campaignRepository;
            _tableRepository = tableRepository;
            _dataFilter = dataFilter;
            _settingProvider = settingProvider;
            _branchOperationGuard = branchOperationGuard;
            _businessDayGuard = businessDayGuard;
            _writeAuthorityContext = writeAuthorityContext;
            _catalogVersionProvider = catalogVersionProvider;
            _currentTerminal = currentTerminal;
            _orderSequenceRepository = orderSequenceRepository;
        }

        /// <summary>
        /// DineIn siparişte masayı doldurulmuş işaretler (zaten doluysa reddeder) - REST-128.
        /// Diğer servis tiplerinde tableId null olmalı (bkz. Order.SetServiceType).
        /// </summary>
        public virtual async Task<Entities.Order> CreateOrderAsync(
            Guid organizationUnitId,
            ServiceType serviceType = ServiceType.Takeaway,
            Guid? tableId = null,
            SalesChannel salesChannel = SalesChannel.InStore)
        {
            // bkz. REST-210 - yeni sipariş stoğa gideceğinden, şube "Sayımda" iken açılamaz. Order,
            // Inventory'ye bağımlı olmadan (bkz. OrderApplicationModule DependsOn - değişmez)
            // doğrudan Shared'daki guard'a bakar.
            await _branchOperationGuard.EnsureStockOperationsAllowedAsync(organizationUnitId);

            // bkz. REST-215 - iş günü açık değilken satış (yeni sipariş) yapılamaz.
            await _businessDayGuard.EnsureDayOpenAsync(organizationUnitId);

            var replay = Restaurant.Shared.Sync.ReplayContext.Operation;
            var orderNumber = replay?.SourceResult.GetProperty("orderNumber").GetString()
                ?? await GenerateOrderNumberAsync(organizationUnitId);
            var order = new Entities.Order(
                replay?.AggregateId ?? GuidGenerator.Create(),
                organizationUnitId,
                orderNumber,
                serviceType,
                tableId,
                salesChannel,
                // bkz. REST-294 - numarayı üreten terminal siparişe de yazılır; numara sonradan
                // değişse bile siparişin hangi terminalde açıldığı izlenebilir kalır.
                ResolveTerminalId());

            // bkz. REST-296 - sipariş, açıldığı andaki katalog sürümüyle damgalanır. Kutuda bu
            // "hangi kopyayla fiyatladım" bilgisidir; bulutta null kalır.
            order.StampCatalogVersion(replay != null && replay.SourceResult.TryGetProperty("catalogVersion", out var stamp)
                && stamp.ValueKind == System.Text.Json.JsonValueKind.String
                ? stamp.GetDateTime() : await _catalogVersionProvider.GetCurrentVersionAsync());
            if (replay != null) order.CreationTime = replay.OccurredAt;

            var authority = _writeAuthorityContext.Current;
            if (authority.Kind == WriteAuthorityKind.Branch)
            {
                if (authority.OrganizationUnitId != organizationUnitId)
                {
                    throw new BusinessException(OrderErrorCodes.OrderWriteAuthorityMismatch)
                        .WithData("OrderOrganizationUnitId", organizationUnitId)
                        .WithData("CurrentOrganizationUnitId", authority.OrganizationUnitId);
                }

                order.AcquireOwnership(organizationUnitId, Restaurant.Shared.Sync.ReplayContext.GetOperationTime(Clock), expectedVersion: 0);
            }

            if (serviceType == ServiceType.DineIn)
            {
                var table = await _tableRepository.GetAsync(tableId!.Value);
                table.Occupy();
                await _tableRepository.UpdateAsync(table, autoSave: true);
            }

            return order;
        }

        /// <summary>
        /// Changes an open order's service type/table while keeping Table occupancy consistent.
        /// The new table is occupied before the previous one is released so an occupied target
        /// can never silently replace an existing order.
        /// </summary>
        public virtual async Task UpdateServiceContextAsync(
            Entities.Order order,
            ServiceType serviceType,
            Guid? tableId)
        {
            if (order.Status != OrderStatus.Open)
            {
                throw new BusinessException(OrderErrorCodes.OrderClosedOrCancelled);
            }

            var previousTableId = order.TableId;
            var previousServiceType = order.ServiceType;

            if (serviceType == ServiceType.DineIn && tableId != previousTableId)
            {
                var nextTable = await _tableRepository.GetAsync(tableId!.Value);
                nextTable.Occupy();
                await _tableRepository.UpdateAsync(nextTable, autoSave: true);
            }

            order.UpdateServiceContext(serviceType, tableId);

            if (previousServiceType == ServiceType.DineIn && previousTableId.HasValue && previousTableId != tableId)
            {
                var previousTable = await _tableRepository.GetAsync(previousTableId.Value);
                previousTable.Release();
                await _tableRepository.UpdateAsync(previousTable, autoSave: true);
            }
        }

        /// <summary>
        /// order.Close()'u masa serbest bırakma ile birlikte yürütür. DineIn siparişlerde
        /// order.Close()'u DOĞRUDAN çağırmak yerine bu metod kullanılmalı - aksi halde masa
        /// dolu kalır (bkz. REST-128).
        /// </summary>
        public virtual async Task CloseOrderAsync(Entities.Order order)
        {
            order.Close(Restaurant.Shared.Sync.ReplayContext.GetOperationTime(Clock));
            await ReleaseTableIfNeededAsync(order);
        }

        /// <summary>
        /// Tüm siparişi iptal eder ve mutfağa gönderilmiş (dolayısıyla stoktan düşülmüş olabilecek)
        /// satırları Zayi'ye çevirir. Bu dönüşümün YENİ olarak hangi satırlarda gerçekleştiğini
        /// (Cancel() çağrılmadan önceki duruma göre) geriye döner - çağıran taraf (OrderAppService)
        /// bu satırlar için Inventory'ye stok telafi bildirimi yayınlar (bkz. REST-137).
        /// </summary>
        public virtual async Task<IReadOnlyList<OrderLine>> CancelOrderAsync(
            Entities.Order order, WasteReason? wasteReason, string? wasteReasonNote)
        {
            var linesBecomingWaste = order.Lines
                .Where(l => l.FiredAt != null && NonTerminalLineStatuses.Contains(l.Status))
                .ToList();

            order.Cancel(wasteReason, wasteReasonNote, Restaurant.Shared.Sync.ReplayContext.GetOperationTime(Clock));
            await ReleaseTableIfNeededAsync(order);

            return linesBecomingWaste;
        }

        private async Task ReleaseTableIfNeededAsync(Entities.Order order)
        {
            if (order.ServiceType != ServiceType.DineIn || order.TableId == null)
            {
                return;
            }

            var table = await _tableRepository.GetAsync(order.TableId.Value);
            table.Release();
            await _tableRepository.UpdateAsync(table, autoSave: true);
        }

        /// <summary>
        /// bkz. REST-180 - siparişe satır ekler; birim FİYAT artık istemciden GELMEZ, siparişin
        /// kendi şube+kanalından (ProductVariantPrice fallback zinciri: varyant+şube+kanal →
        /// varyant+şube → varyant varsayılanı) sunucu tarafından çözülüp donduğu gibi, birim maliyet
        /// de siparişin açıldığı şubenin ProductOrganizationUnit.Cost'undan otomatik okunup satıra
        /// donuk olarak yazılır (REST-99). Şube için kayıt yoksa veya Cost hesaplanmamışsa (null),
        /// satır yine oluşur - maliyet null kalır, 0 ile karıştırılmaz.
        /// </summary>
        public virtual async Task<OrderLine> AddLineAsync(
            Entities.Order order,
            Guid productVariantId,
            decimal quantity,
            List<Guid>? selectedModifierOptionIds = null)
        {
            // bkz. REST-210 - mevcut adisyona satır eklemek de stoğa gidecek, aynı guard uygulanır.
            await _branchOperationGuard.EnsureStockOperationsAllowedAsync(order.OrganizationUnitId);

            // bkz. REST-215 - AYNI gerekçe: satır eklemek de satıştır.
            await _businessDayGuard.EnsureDayOpenAsync(order.OrganizationUnitId);

            var variant = await _productVariantRepository.GetAsync(productVariantId);
            await EnsureVariantIsOnAnActiveMenuAsync(variant.Id, order.OrganizationUnitId, order.SalesChannel);
            var unitCost = await GetProductCostAsync(productVariantId, order.OrganizationUnitId);
            var taxRate = await GetEffectiveTaxRateAsync(variant);
            var unitPrice = await GetEffectivePriceAsync(variant, order.OrganizationUnitId, order.SalesChannel);
            var selectedModifiers = await ResolveModifierSelectionsAsync(variant.ProductId, order.OrganizationUnitId, selectedModifierOptionIds ?? new List<Guid>());
            return order.AddLine(productVariantId, quantity, unitPrice, taxRate, unitCost, selectedModifiers);
        }

        /// <summary>
        /// bkz. REST-184 - satır eklenen varyantın, siparişin ANDAKİ şube/kanal/saat/gününde
        /// geçerli en az bir Menu'ye ait olduğunu doğrular. KRİTİK geriye-uyumluluk kuralı: bir
        /// varyant HİÇBİR menüye atanmamışsa kısıtlanmaz - aksi halde bu ticket'tan ÖNCE var olan
        /// (menüsüz) tüm ürünler menüye atanana kadar satılamaz hale gelirdi.
        /// </summary>
        private async Task EnsureVariantIsOnAnActiveMenuAsync(Guid productVariantId, Guid organizationUnitId, SalesChannel salesChannel)
        {
            var menuIds = (await _menuItemRepository.GetListAsync(mi => mi.ProductVariantId == productVariantId))
                .Select(mi => mi.MenuId)
                .ToList();

            if (menuIds.Count == 0)
            {
                return;
            }

            var menus = await _menuRepository.GetListAsync(m => menuIds.Contains(m.Id) && m.IsActive, includeDetails: true);
            var now = Restaurant.Shared.Sync.ReplayContext.GetOperationTime(Clock);

            var isOnValidMenu = menus.Any(m =>
                m.IsAvailableIn(organizationUnitId) && m.IsAvailableForChannel(salesChannel) && m.IsValidAt(now));

            if (!isOnValidMenu)
            {
                throw new BusinessException(OrderErrorCodes.ProductNotAvailableOnActiveMenu)
                    .WithData("ProductVariantId", productVariantId);
            }
        }

        /// <summary>
        /// bkz. REST-185 - siparişin geçerli (terminal olmayan) satırları için aktif kampanyaları
        /// çözer, her satır için EN İYİ (tek) kampanyanın indirim tutarını hesaplar ve
        /// Order.ApplyCampaignDiscounts ile idempotent uygular (additif/stacking DEĞİL - kullanıcı
        /// kararı). Ödeme ALINMIŞSA (kısmi dahi olsa) SESSİZCE HİÇBİR ŞEY YAPMADAN döner -
        /// Order.AddLine bugün EnsureNoPaymentReceived KONTROLÜ YAPMADIĞINDAN (yalnızca EnsureOpen),
        /// kısmi ödemeli açık bir siparişe hâlâ satır eklenebiliyor; bu durumda
        /// ApplyCampaignDiscounts'u çağırmak DiscountCannotBeChangedAfterPayment fırlatıp
        /// AddLineAsync/VoidLineAsync/... akışlarını KIRARDI - bu yüzden burada ÖNCEDEN guard'lanır.
        /// </summary>
        public virtual async Task RecalculateCampaignDiscountsAsync(Entities.Order order)
        {
            if (order.CalculateAmountPaid() > 0)
            {
                return;
            }

            var eligibleLines = order.Lines
                .Where(l => l.Status is not (OrderLineStatus.Voided or OrderLineStatus.Comp or OrderLineStatus.Waste))
                .ToList();

            if (eligibleLines.Count == 0)
            {
                order.ApplyCampaignDiscounts(new Dictionary<OrderLine, (decimal Amount, Guid CampaignId)>());
                return;
            }

            var now = Restaurant.Shared.Sync.ReplayContext.GetOperationTime(Clock);
            var activeCampaigns = (await _campaignRepository.GetListAsync(c => c.IsActive, includeDetails: true))
                .Where(c => c.IsAvailableIn(order.OrganizationUnitId) && c.IsAvailableForChannel(order.SalesChannel) && c.IsValidAt(now))
                .OrderBy(c => c.DisplayOrder)
                .ThenBy(c => c.Id)
                .ToList();

            if (activeCampaigns.Count == 0)
            {
                order.ApplyCampaignDiscounts(new Dictionary<OrderLine, (decimal Amount, Guid CampaignId)>());
                return;
            }

            // Satırlardaki varyantların kategori + "hangi menülerde" bilgisini toplu çöz (N+1 önle).
            var variantIds = eligibleLines.Select(l => l.ProductVariantId).Distinct().ToList();
            var variants = (await _productVariantRepository.GetListAsync(v => variantIds.Contains(v.Id))).ToDictionary(v => v.Id);
            var productIds = variants.Values.Select(v => v.ProductId).Distinct().ToList();
            var products = (await _productRepository.GetListAsync(p => productIds.Contains(p.Id))).ToDictionary(p => p.Id);
            var menuItems = await _menuItemRepository.GetListAsync(mi => variantIds.Contains(mi.ProductVariantId));
            var variantMenuIds = menuItems.GroupBy(mi => mi.ProductVariantId)
                .ToDictionary(g => g.Key, g => (IReadOnlyCollection<Guid>)g.Select(mi => mi.MenuId).ToList());

            Guid CategoryOf(Guid variantId) =>
                variants.TryGetValue(variantId, out var v) && products.TryGetValue(v.ProductId, out var p) ? p.CategoryId : Guid.Empty;

            // campaignId -> (satır referansı -> aday tutar). OrderLine.Id (int) DEĞİL, referans
            // anahtarlanır - bkz. Order.ApplyCampaignDiscounts üstü açıklama (Id, henüz kaydedilmemiş
            // birden fazla satırda 0 olarak çakışabilir).
            var candidates = new Dictionary<Guid, Dictionary<OrderLine, decimal>>();

            foreach (var campaign in activeCampaigns)
            {
                var matchingLines = eligibleLines.Where(l =>
                    campaign.IsApplicableToVariant(l.ProductVariantId, CategoryOf(l.ProductVariantId),
                        variantMenuIds.TryGetValue(l.ProductVariantId, out var m) ? m : Array.Empty<Guid>())).ToList();

                if (matchingLines.Count == 0)
                {
                    continue;
                }

                candidates[campaign.Id] = campaign.DiscountType == CampaignDiscountType.Percentage
                    ? matchingLines.ToDictionary(l => l, l =>
                        Math.Min(l.Quantity * l.UnitPrice, Math.Round(l.Quantity * l.UnitPrice * campaign.DiscountValue / 100m, 2, MidpointRounding.AwayFromZero)))
                    : Entities.Order.DistributeProportionally(matchingLines, Math.Min(campaign.DiscountValue, matchingLines.Sum(l => l.Quantity * l.UnitPrice)));
            }

            // Satır başına: en yüksek aday tutarlı TEK kampanya kazanır (additif DEĞİL - bkz. kullanıcı kararı).
            var winners = new Dictionary<OrderLine, (decimal Amount, Guid CampaignId)>();
            foreach (var line in eligibleLines)
            {
                var best = 0m;
                Guid? bestCampaignId = null;

                foreach (var (campaignId, perLine) in candidates)
                {
                    if (perLine.TryGetValue(line, out var amount) && amount > best)
                    {
                        best = amount;
                        bestCampaignId = campaignId;
                    }
                }

                if (bestCampaignId.HasValue)
                {
                    winners[line] = (best, bestCampaignId.Value);
                }
            }

            order.ApplyCampaignDiscounts(winners);
        }

        /// <summary>
        /// bkz. REST-183 - seçili modifier opsiyonlarını ürüne atanmış AKTİF gruplara/opsiyonlara
        /// göre doğrular (listede KOPYA varsa/zorunlu grup atlanmışsa/single-select grupta birden fazla seçim varsa/
        /// opsiyon bu ürüne ait değilse ya da BU ŞUBEDE satışa açık değilse hata) ve Name+ExtraCharge'ı
        /// O ANDAKİ değerlerinden DONDURUP OrderLineModifierSelection listesi olarak döner (UnitPrice/
        /// UnitCost/TaxRate ile AYNI freeze-at-add-time deseni).
        ///
        /// bkz. REST-183b - ExtraCharge ve satış uygunluğu artık ModifierOption'ın kendi alanı DEĞİL,
        /// ŞUBEYE ÖZEL (ModifierOptionOrganizationUnit) - GetProductCostAsync İLE AYNI şekilde ambient
        /// OU filtresi devre dışı bırakılıp organizationUnitId AÇIKÇA sorguya verilir.
        /// </summary>
        private async Task<List<OrderLineModifierSelection>> ResolveModifierSelectionsAsync(
            Guid productId, Guid organizationUnitId, List<Guid> selectedOptionIds)
        {
            // Aynı opsiyonun iki kez gönderilmesi bilinçli bir "x2" DEĞİL: modelde adet kavramı yok
            // (ModifierGroup yalnız IsRequired + SelectionType taşır), ek ücret iki kez toplanırken
            // (bkz. OrderLine.ModifierChargeAmount) stok tarafı kümeyle çalıştığı için bir kez düşer
            // (bkz. ProductConsumptionResolver.ApplyModifierIngredientDeltasAsync) ve aşağıdaki grup
            // doğrulaması TEKİL opsiyon saydığı için Single grup koruması da delinirdi. Sessizce
            // tekilleştirmek yerine reddediliyor - istemci hatası görünür kalsın.
            var duplicateOptionId = selectedOptionIds
                .GroupBy(id => id)
                .FirstOrDefault(g => g.Count() > 1)?.Key;

            if (duplicateOptionId.HasValue)
            {
                throw new BusinessException(OrderErrorCodes.DuplicateModifierOptionSelected)
                    .WithData("ModifierOptionId", duplicateOptionId.Value);
            }

            var assignedGroupIds = (await _productModifierGroupAssignmentRepository.GetListAsync(
                a => a.ProductId == productId)).Select(a => a.ModifierGroupId).ToList();

            var groups = await _modifierGroupRepository.GetListAsync(
                g => assignedGroupIds.Contains(g.Id) && g.IsActive);
            var groupIds = groups.Select(g => g.Id).ToHashSet();

            // bkz. ModifierOption sınıf üstü açıklaması - BAĞIMSIZ bir aggregate (ProductVariantPrice
            // İLE AYNI desen), ModifierGroup'un owned koleksiyonu DEĞİL.
            var optionsInAssignedGroups = groupIds.Count == 0
                ? new List<ModifierOption>()
                : await _modifierOptionRepository.GetListAsync(o => groupIds.Contains(o.ModifierGroupId));

            var selections = new List<OrderLineModifierSelection>();
            var selectedIdSet = new HashSet<Guid>(selectedOptionIds);

            List<ModifierOptionOrganizationUnit> branchSettings;
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                branchSettings = selectedIdSet.Count == 0
                    ? new List<ModifierOptionOrganizationUnit>()
                    : await _modifierOptionOrganizationUnitRepository.GetListAsync(
                        x => selectedIdSet.Contains(x.ModifierOptionId) && x.OrganizationUnitId == organizationUnitId);
            }

            foreach (var optionId in selectedOptionIds)
            {
                var option = optionsInAssignedGroups.FirstOrDefault(o => o.Id == optionId);

                if (option == null)
                {
                    throw new BusinessException(OrderErrorCodes.ModifierOptionNotApplicableToProduct)
                        .WithData("ProductId", productId)
                        .WithData("ModifierOptionId", optionId);
                }

                var branchSetting = branchSettings.FirstOrDefault(b => b.ModifierOptionId == optionId);

                if (branchSetting == null || !branchSetting.IsAvailableForSale)
                {
                    throw new BusinessException(OrderErrorCodes.ModifierOptionInactive)
                        .WithData("ModifierOptionId", optionId)
                        .WithData("OrganizationUnitId", organizationUnitId);
                }

                selections.Add(new OrderLineModifierSelection(option.ModifierGroupId, option.Id, option.Name, branchSetting.ExtraCharge));
            }

            foreach (var group in groups)
            {
                var selectedInGroup = optionsInAssignedGroups.Count(o => o.ModifierGroupId == group.Id && selectedIdSet.Contains(o.Id));

                if (group.IsRequired && selectedInGroup == 0)
                {
                    throw new BusinessException(OrderErrorCodes.RequiredModifierGroupNotSelected)
                        .WithData("ModifierGroupId", group.Id);
                }

                if (group.SelectionType == ModifierSelectionType.Single && selectedInGroup > 1)
                {
                    throw new BusinessException(OrderErrorCodes.MultipleOptionsSelectedForSingleSelectGroup)
                        .WithData("ModifierGroupId", group.Id);
                }
            }

            return selections;
        }

        /// <summary>
        /// Şube açıkça parametre olarak geldiğinden (order.OrganizationUnitId), ambient/current-OU'ya
        /// göre çalışan global IMultiOrganizationUnit filtresi burada bilinçli olarak devre dışı
        /// bırakılır (bkz. ProductManager - aynı desen).
        /// </summary>
        private async Task<decimal?> GetProductCostAsync(Guid productVariantId, Guid organizationUnitId)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var link = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                    x => x.ProductVariantId == productVariantId && x.OrganizationUnitId == organizationUnitId);

                return link?.Cost;
            }
        }

        /// <summary>
        /// bkz. REST-181 - Product.TaxRate (override) → ProductCategory.TaxRate (kategori
        /// varsayılanı) → ProductSettings.DefaultTaxRatePercentage (tenant ayarı, her zaman bir
        /// değeri var) zincirini Order.Domain'den DOĞRUDAN çözer - Restaurant.Product.Domain'in
        /// ProductManager.GetEffectiveTaxRateAsync'ini DomainService-to-DomainService çağırmak bu
        /// modüldeki desende YOK (GetProductCostAsync'in de yaptığı gibi Order, Product'ın
        /// repository'lerine doğrudan bakar) - bu yüzden AYNI 3 katmanlı çözümleme burada
        /// TEKRARLANIR.
        /// </summary>
        private async Task<decimal> GetEffectiveTaxRateAsync(ProductVariant variant)
        {
            var product = await _productRepository.GetAsync(variant.ProductId);

            if (product.TaxRate.HasValue)
            {
                return product.TaxRate.Value;
            }

            // FindAsync (GetAsync DEĞİL) - kategori ürün oluşturulduktan sonra silinmiş olabilir,
            // bu durumda hata fırlatmak yerine ayar varsayılanına düşülür (bkz. ProductManager'daki
            // AYNI gerekçe).
            var category = await _categoryRepository.FindAsync(product.CategoryId);
            if (category?.TaxRate.HasValue == true)
            {
                return category.TaxRate!.Value;
            }

            return await _settingProvider.GetAsync<decimal>(ProductSettings.DefaultTaxRatePercentage);
        }

        /// <summary>
        /// bkz. REST-180 - varyant+şube+kanal → varyant+şube (kanaldan bağımsız) → ProductVariant.Price
        /// (varsayılan) zincirini Order.Domain'den DOĞRUDAN çözer - GetEffectiveTaxRateAsync'in
        /// zaten yaptığı gibi Restaurant.Product.Domain'in ProductManager'ını DomainService-to-
        /// DomainService çağırmak bu modüldeki desende YOK, Order kendi repository'lerine bakar.
        /// </summary>
        private async Task<decimal> GetEffectivePriceAsync(ProductVariant variant, Guid organizationUnitId, SalesChannel salesChannel)
        {
            var overridePrice = await _productVariantPriceRepository.FindEffectiveAsync(variant.Id, organizationUnitId, salesChannel);
            return overridePrice?.Price ?? variant.Price;
        }

        #region Satır yaşam döngüsü (REST-104/119/192/193/194)

        /// <summary>
        /// Seçili satırları Mutfakta'ya alır; FiredAt damgasını Order kendisi atar (bkz. REST-104
        /// sorumluluk dağılımı - Order, Inventory'nin stok düşümünün gerçekten başarılı olup
        /// olmadığını bilemeyeceğinden, damga "mutfağa gönderildi" anlamına gelir, "stok düşüldü"
        /// anlamına gelmez). Geriye dönen liste, OrderAppService'in OrderLineFiredEto yayınlaması
        /// için kullanılır.
        ///
        /// bkz. REST-210 - mutfağa geçiş asıl stok hareketini TETİKLEYEN adım olduğundan guard
        /// burada da uygulanır (bu yüzden metot async'e çevrildi - tek çağıran yer
        /// OrderAppService.FireLinesAsync).
        /// </summary>
        public virtual async Task<IReadOnlyList<OrderLine>> FireLinesAsync(Entities.Order order, IReadOnlyCollection<int> lineIds)
        {
            await _branchOperationGuard.EnsureStockOperationsAllowedAsync(order.OrganizationUnitId);
            await _businessDayGuard.EnsureDayOpenAsync(order.OrganizationUnitId);

            var lines = ResolveLines(order, lineIds);
            order.FireLines(lines, Restaurant.Shared.Sync.ReplayContext.GetOperationTime(Clock));
            return lines;
        }

        /// <summary>KDS'nin satırı üstlenme eylemi; yaşam döngüsü durumunu değiştirmez.</summary>
        public virtual void StartPreparingLines(Entities.Order order, IReadOnlyCollection<int> lineIds)
        {
            order.StartPreparingLines(ResolveLines(order, lineIds), Restaurant.Shared.Sync.ReplayContext.GetOperationTime(Clock));
        }

        /// <summary>bkz. REST-229 - ReadyAt damgası için Clock.Now burada, FireLinesAsync İLE AYNI şekilde açıkça geçirilir.</summary>
        public virtual void MarkLinesReady(Entities.Order order, IReadOnlyCollection<int> lineIds)
        {
            foreach (var line in ResolveLines(order, lineIds))
            {
                order.MarkLineReady(line, Restaurant.Shared.Sync.ReplayContext.GetOperationTime(Clock));
            }
        }

        /// <summary>bkz. MarkLinesReady - DeliveredAt İLE AYNI gerekçe.</summary>
        public virtual void MarkLinesDelivered(Entities.Order order, IReadOnlyCollection<int> lineIds)
        {
            foreach (var line in ResolveLines(order, lineIds))
            {
                order.MarkLineDelivered(line, Restaurant.Shared.Sync.ReplayContext.GetOperationTime(Clock));
            }
        }

        /// <summary>
        /// bkz. REST-200/201: mutfak gerektirmeyen satırları doğrudan Teslim'e geçirir. Hangi
        /// ürünlerin bu yola girebileceğinin (StockMode) doğrulanması OrderAppService'te (cross-module)
        /// yapılır - bu metod çağrıldığında zaten doğrulanmış olduğunu varsayar. Geriye dönen liste,
        /// OrderAppService'in OrderLineDeliveredEto yayınlaması için kullanılır.
        ///
        /// bkz. REST-210 - mutfaksız ürünler için bu, FireLinesAsync'in TAM fonksiyonel eşdeğeri
        /// (stok hareketini tetikleyen adım burası) - aynı guard, aynı gerekçeyle uygulanır. Guard
        /// olmadan Order satırı "Teslim Edildi" işaretlerdi ama Inventory'nin event handler'ı
        /// REST-209 guard'ına takılıp stok hiç düşmezdi - sessiz bir tutarsızlık.
        /// </summary>
        public virtual async Task<IReadOnlyList<OrderLine>> DeliverLinesDirectlyAsync(Entities.Order order, IReadOnlyCollection<int> lineIds)
        {
            await _branchOperationGuard.EnsureStockOperationsAllowedAsync(order.OrganizationUnitId);
            await _businessDayGuard.EnsureDayOpenAsync(order.OrganizationUnitId);

            var lines = ResolveLines(order, lineIds);
            order.DeliverLinesDirectly(lines, Restaurant.Shared.Sync.ReplayContext.GetOperationTime(Clock));
            return lines;
        }

        /// <summary>Mutfağa gitmemiş (Yeni) satırı iptal eder - stok hiç hareket etmediğinden Inventory'ye bildirim gerekmez.</summary>
        public virtual void VoidLine(Entities.Order order, int lineId)
        {
            order.VoidLine(ResolveLine(order, lineId));
        }

        /// <summary>Geriye dönen satır, OrderAppService'in OrderLineVoidedEto (Type=Comp) yayınlaması için kullanılır.</summary>
        public virtual OrderLine CompLine(Entities.Order order, int lineId)
        {
            var line = ResolveLine(order, lineId);
            order.CompLine(line);
            return line;
        }

        /// <summary>Geriye dönen satır, OrderAppService'in OrderLineVoidedEto (Type=Waste) yayınlaması için kullanılır.</summary>
        public virtual OrderLine WasteLine(Entities.Order order, int lineId, WasteReason reason, string? note)
        {
            var line = ResolveLine(order, lineId);
            order.WasteLine(line, reason, note);
            return line;
        }

        private static OrderLine ResolveLine(Entities.Order order, int lineId)
        {
            var line = order.Lines.FirstOrDefault(l => l.Id == lineId);
            if (line == null)
            {
                throw new BusinessException(OrderErrorCodes.OrderLineNotFound)
                    .WithData("OrderId", order.Id)
                    .WithData("LineId", lineId);
            }

            return line;
        }

        private static List<OrderLine> ResolveLines(Entities.Order order, IReadOnlyCollection<int> lineIds)
        {
            var lines = order.Lines.Where(l => lineIds.Contains(l.Id)).ToList();

            if (lines.Count != lineIds.Count)
            {
                throw new BusinessException(OrderErrorCodes.OrderLineNotFound)
                    .WithData("OrderId", order.Id);
            }

            return lines;
        }

        #endregion

        /// <summary>
        /// bkz. REST-294 / REST-308 - sipariş numarasını şube + terminal + gün sayacından üretir.
        ///
        /// Önceki uygulama 4 haneli RASTGELE bir son ek kullanıyordu ve numarada saat bileşeni
        /// yoktu; bir şubenin o günkü tüm siparişleri 65.536'lık tek havuzu paylaşıyordu. Doğum
        /// günü paradoksu gereği günde 200 siparişte çakışma olasılığı %26'ya çıkıyor, çakışma
        /// anında unique index ihlali fırlıyor ve <b>sipariş hiç açılamıyordu</b> (REST-308).
        ///
        /// Sayaç deterministik olduğu için çakışma artık imkânsızdır — olasılık düşürülmedi,
        /// ortadan kaldırıldı.
        /// </summary>
        public virtual async Task<string> GenerateOrderNumberAsync(Guid organizationUnitId)
        {
            var terminalId = ResolveTerminalId();
            var sequenceDate = Restaurant.Shared.Sync.ReplayContext.GetOperationTime(Clock).Date;

            var sequence = await _orderSequenceRepository.GetOrCreateAsync(
                organizationUnitId,
                terminalId,
                sequenceDate,
                () => new OrderSequence(GuidGenerator.Create(), organizationUnitId, terminalId, sequenceDate));

            var next = sequence.GetNext();
            await _orderSequenceRepository.UpdateAsync(sequence, autoSave: false);

            var format = await _settingProvider.GetOrNullAsync(OrderSettings.OrderNumberFormat);
            if (string.IsNullOrWhiteSpace(format))
            {
                format = OrderConsts.DefaultOrderNumberFormat;
            }

            return format
                .Replace("{Branch}", await GetBranchCodeAsync(organizationUnitId), StringComparison.Ordinal)
                .Replace("{Terminal}", ResolveTerminalCode(), StringComparison.Ordinal)
                .Replace("{Date}", sequenceDate.ToString("yyyyMMdd"), StringComparison.Ordinal)
                .Replace("{Sequence}", next.ToString($"D{OrderConsts.OrderSequenceDigits}"), StringComparison.Ordinal);
        }

        /// <summary>
        /// Şube otoritesinde terminal ZORUNLUDUR: kutuda birden çok terminal aynı anda numara
        /// üretir ve sayaç terminal başına tutulmazsa çakışırlar. Bulut otoritesinde terminal
        /// kavramı yoktur (sipariş bir terminale bağlı değildir) ve tek yazar zaten buluttur;
        /// orada <c>null</c> tek bir sayaç satırında toplanır.
        ///
        /// Terminal atanmamış bir ŞUBE bağlamı sessizce varsayılana düşmez — yanlış numaralanmış
        /// sipariş, sonradan ancak mutabakatta fark edilir.
        /// </summary>
        private Guid? ResolveTerminalId()
        {
            if (_writeAuthorityContext.Current.Kind != WriteAuthorityKind.Branch)
            {
                return null;
            }

            if (!_currentTerminal.Id.HasValue)
            {
                throw new BusinessException(OrderErrorCodes.OrderTerminalRequired);
            }

            return _currentTerminal.Id;
        }

        private string ResolveTerminalCode()
        {
            var code = _currentTerminal.Code;
            if (string.IsNullOrWhiteSpace(code))
            {
                return OrderConsts.CloudTerminalCode;
            }

            return code.Length > OrderConsts.MaxTerminalCodeLength
                ? code[..OrderConsts.MaxTerminalCodeLength]
                : code;
        }

        private async Task<string> GetBranchCodeAsync(Guid organizationUnitId)
        {
            var organizationUnit = await _organizationUnitRepository.GetAsync(organizationUnitId);
            return OrganizationUnit.GetLastUnitCode(organizationUnit.Code);
        }
    }
}
