using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Dtos.StockCountDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Permissions;
using Restaurant.Inventory.Repositories;
using Restaurant.Order.Features;
using Restaurant.Shared;
using Restaurant.Shared.Data;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Users;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Envanter sayımı (bkz. REST-146/164-167/208). Tüm repository yazma çağrıları autoSave:true
    /// kullanır - Lines, ayrı tabloda tutulan owned bir koleksiyon olduğundan (bkz. PurchaseOrder/
    /// GoodsReceipt ile aynı gerekçe), SaveChanges hemen çalışmazsa aynı işlem içindeki bir
    /// sonraki GetAsync sorgusu henüz yazılmamış satırları göremez.
    /// </summary>
    public class StockCountAppService : AppService, IStockCountAppService
    {
        private readonly IStockCountRepository _stockCountRepository;
        private readonly IIngredientRepository _ingredientRepository;
        private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
        private readonly IStockTransactionRepository _stockTransactionRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly InventoryManager _inventoryManager;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IOpenOrderCountProvider _openOrderCountProvider;
        private readonly BranchOperationStateManager _branchOperationStateManager;
        private readonly IStockTransferRepository _stockTransferRepository;
        private readonly IPurchaseOrderRepository _purchaseOrderRepository;
        private readonly IStockVisibilityGuard _stockVisibilityGuard;

        public StockCountAppService(
            IStockCountRepository stockCountRepository,
            IIngredientRepository ingredientRepository,
            IRepository<IngredientDefinition, Guid> definitionRepository,
            IStockTransactionRepository stockTransactionRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            InventoryManager inventoryManager,
            ICurrentOrganizationUnit currentOu,
            IOpenOrderCountProvider openOrderCountProvider,
            BranchOperationStateManager branchOperationStateManager,
            IStockTransferRepository stockTransferRepository,
            IPurchaseOrderRepository purchaseOrderRepository,
            IStockVisibilityGuard stockVisibilityGuard)
        {
            _stockCountRepository = stockCountRepository;
            _ingredientRepository = ingredientRepository;
            _definitionRepository = definitionRepository;
            _stockTransactionRepository = stockTransactionRepository;
            _organizationUnitRepository = organizationUnitRepository;
            _inventoryManager = inventoryManager;
            _currentOu = currentOu;
            _openOrderCountProvider = openOrderCountProvider;
            _branchOperationStateManager = branchOperationStateManager;
            _stockTransferRepository = stockTransferRepository;
            _purchaseOrderRepository = purchaseOrderRepository;
            _stockVisibilityGuard = stockVisibilityGuard;
        }

        [Authorize(Policy = InventoryPermissions.StockCounts.View)]
        public async Task<StockCountDto> GetAsync(Guid id)
        {
            var stockCount = await _stockCountRepository.GetAsync(id);
            return await BuildDtoAsync(stockCount);
        }

        [Authorize(Policy = InventoryPermissions.StockCounts.View)]
        public async Task<PagedResultDto<StockCountDto>> GetListAsync(GetStockCountListDto input)
        {
            var totalCount = await _stockCountRepository.GetCountAsync(
                status: input.Status,
                fromDate: input.FromDate,
                toDate: input.ToDate);

            var stockCounts = await _stockCountRepository.GetListAsync(
                status: input.Status,
                fromDate: input.FromDate,
                toDate: input.ToDate,
                sorting: input.Sorting,
                skipCount: input.SkipCount,
                maxResultCount: input.MaxResultCount);

            if (stockCounts.Count == 0)
            {
                return new PagedResultDto<StockCountDto>(totalCount, new List<StockCountDto>());
            }

            var dtos = new List<StockCountDto>();
            foreach (var stockCount in stockCounts)
            {
                dtos.Add(await BuildDtoAsync(stockCount));
            }

            return new PagedResultDto<StockCountDto>(totalCount, dtos);
        }

        /// <summary>
        /// bkz. REST-208 - yalnızca Taslak üretir; teorik stok/maliyet OKUNMAZ (dondurma anındaki
        /// TAZE değer olsun diye bu StartAsync'e ertelendi). Kısmi sayımda seçilen kapsam ID'leri
        /// var olduğu doğrulanıp (fail-fast) SetScope ile saklanır - StartAsync bunları tekrar
        /// TAZE veriyle sorgulayacak.
        /// </summary>
        [Authorize(Policy = InventoryPermissions.StockCounts.Create)]
        public async Task<StockCountDto> CreateAsync(CreateStockCountDto input)
        {
            if (!_currentOu.Id.HasValue)
            {
                throw new BusinessException(SharedErrorCodes.CurrentNotSelected)
                    .WithData("Header", "X-OrganizationUnitId");
            }

            if (await _stockCountRepository.HasOpenSessionAsync())
            {
                throw new BusinessException(InventoryErrorCodes.StockCountSessionAlreadyOpen);
            }

            var countNumber = await GenerateCountNumberAsync(_currentOu.Id.Value);
            var stockCount = new StockCount(GuidGenerator.Create(), _currentOu.Id.Value, countNumber, input.IsFullCount, input.Notes);

            if (!input.IsFullCount)
            {
                if (input.IngredientIds == null || input.IngredientIds.Count == 0)
                {
                    throw new BusinessException(InventoryErrorCodes.StockCountMustHaveAtLeastOneLine);
                }

                await _ingredientRepository.GetListWithDefinitionByIdsAsync(input.IngredientIds);
                stockCount.SetScope(input.IngredientIds);
            }

            await _stockCountRepository.InsertAsync(stockCount, autoSave: true);

            return await BuildDtoAsync(stockCount);
        }

        /// <summary>
        /// bkz. REST-208 - Taslak'ı Sayımda'ya geçirir. Sırayla: açık adisyon kontrolü, teorik
        /// stok/maliyetin TAZE okunup dondurulması, ve yalnızca tam sayımda (IsFullCount) şubenin
        /// REST-207 üzerinden dondurulması - hepsi tek ambient UOW içinde.
        /// </summary>
        [Authorize(Policy = InventoryPermissions.StockCounts.Start)]
        public async Task<StockCountDto> StartAsync(Guid id)
        {
            var stockCount = await _stockCountRepository.GetAsync(id);

            // bkz. REST-259/REST-260/262 - KARAR: sessizce atla (hata fırlatma). Order feature
            // kapalıysa "açık adisyon" kavramı hiç yok - kontrolü atlamak (0 açık adisyon varsaymak)
            // veri tutarsızlığı ÜRETMEZ; tam tersine hata fırlatmak, Order'la hiç ilgisi olmayan bir
            // sayım işlemini Order'ın açık/kapalı durumuna gereksiz yere bağımlı kılardı.
            if (await FeatureChecker.IsEnabledAsync(OrderFeatures.GroupName))
            {
                var openOrderCount = await _openOrderCountProvider.GetOpenOrderCountAsync(stockCount.OrganizationUnitId);
                if (openOrderCount > 0)
                {
                    throw new BusinessException(InventoryErrorCodes.StockCountBranchHasOpenOrders)
                        .WithData("OpenOrderCount", openOrderCount);
                }
            }

            var candidates = stockCount.IsFullCount
                ? await _ingredientRepository.GetActiveListWithDefinitionAsync()
                : await _ingredientRepository.GetListWithDefinitionByIdsAsync(stockCount.ScopeIngredientIds);

            var seeds = candidates.Select(c => (c.Ingredient.Id, c.Ingredient.CurrentStock, c.Ingredient.UnitCost));
            stockCount.Start(seeds, Clock.Now);

            await _stockCountRepository.UpdateAsync(stockCount, autoSave: true);

            if (stockCount.IsFullCount)
            {
                await _branchOperationStateManager.FreezeAsync(
                    stockCount.OrganizationUnitId, BranchFreezeReason.StockCount, stockCount.Id, CurrentUser.GetId());
            }

            var dto = await BuildDtoAsync(stockCount);

            // bkz. REST-209 - engelleyici DEĞİL, yalnızca bilgilendirici: sayım sırasında bu şubeye
            // gelen mal (yolda transfer/bekleyen mal kabul) fiziksel olarak kapıda olsa da teslim
            // alma/kabul guard tarafından reddedileceğinden depoda görünmeyecek - sayımcı bunu
            // bilerek dışarıda tutmalı. Yalnızca StartAsync yanıtında dolu, BuildDtoAsync'e
            // gömülmez (bkz. tasarım kararı 5 - her GetAsync'te ekstra sorgu + eski sayımlarda
            // yanıltıcı canlı veri riski).
            dto.InTransitTransferCount = await _stockTransferRepository.GetIncomingInTransitCountAsync(stockCount.OrganizationUnitId);
            dto.PendingGoodsReceiptCount = await _purchaseOrderRepository.GetCountByOrganizationUnitAsync(
                stockCount.OrganizationUnitId, (int)PurchaseOrderStatus.Sent);

            return dto;
        }

        [Authorize(Policy = InventoryPermissions.StockCounts.Update)]
        public async Task<StockCountDto> SetLineActualQuantityAsync(Guid id, Guid ingredientId, SetStockCountLineActualQuantityDto input)
        {
            var stockCount = await _stockCountRepository.GetAsync(id);

            decimal? baseQuantity = null;
            decimal? theoreticalQuantityAtCountTime = null;
            if (input.Quantity.HasValue)
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);
                var unitCode = string.IsNullOrWhiteSpace(input.UnitCode) ? definition.BaseUnit.Code : input.UnitCode;

                baseQuantity = definition.ConvertToBaseUnit(input.Quantity.Value, unitCode);

                // bkz. REST-212 - teorik deger T0'da degil, TAM OLARAK bu sayimin yapildigi anda
                // (Ingredient.CurrentStock buradan TAZE okunarak) donuyor; boylece T0->Tc arasi
                // olusan hareketler onay anindaki delta hesabina ikinci kez karismiyor.
                theoreticalQuantityAtCountTime = ingredient.CurrentStock;
            }

            stockCount.SetLineActualQuantity(ingredientId, baseQuantity, theoreticalQuantityAtCountTime, Clock.Now);

            await _stockCountRepository.UpdateAsync(stockCount, autoSave: true);

            return await BuildDtoAsync(stockCount);
        }

        [Authorize(Policy = InventoryPermissions.StockCounts.Approve)]
        public async Task<StockCountDto> ApproveAsync(Guid id)
        {
            var stockCount = await _stockCountRepository.GetAsync(id);

            stockCount.Approve(CurrentUser.GetId(), Clock.Now);

            await _stockCountRepository.UpdateAsync(stockCount, autoSave: true);

            var linesToPost = stockCount.Lines
                .Where(l => l.IsCounted && l.DifferenceQuantity.HasValue && l.DifferenceQuantity.Value != 0)
                .ToList();

            if (linesToPost.Count > 0)
            {
                var ingredientIds = linesToPost.Select(l => l.IngredientId).ToList();
                var ingredients = (await _ingredientRepository.GetListAsync(i => ingredientIds.Contains(i.Id)))
                    .ToDictionary(i => i.Id);

                var definitionIds = ingredients.Values.Select(i => i.IngredientDefinitionId).Distinct().ToList();
                var definitions = (await _definitionRepository.GetListAsync(d => definitionIds.Contains(d.Id)))
                    .ToDictionary(d => d.Id);

                foreach (var line in linesToPost)
                {
                    var ingredient = ingredients[line.IngredientId];
                    var definition = definitions[ingredient.IngredientDefinitionId];
                    var diff = line.DifferenceQuantity!.Value;

                    // REST-167 (4): maliyet güncellenmez - AddStockOnceAsync unitCost'u yalnızca
                    // type == Purchase iken günceller, bu yüzden unitCost BİLEREK geçilmiyor.
                    // REST-209: overrideBranchFreeze:true - sayım onayının kendi Adjustment
                    // hareketleri, tam da bu hareketlerin kaldıracağı dondurmaya TAKILMAMALI.
                    if (diff > 0)
                    {
                        await _inventoryManager.AddStockAsync(
                            ingredient.Id, diff, definition.BaseUnit.Code, StockTransactionType.Adjustment,
                            unitCost: null, referenceNumber: stockCount.CountNumber, notes: L["Note:StockCountSurplus"].Value,
                            overrideBranchFreeze: true);
                    }
                    else
                    {
                        // REST-167 (1)+(3): DELTA yazılır (mutlak atama değil) ve AllowNegativeStock
                        // ayarı GEÇERSİZ KILINIR (bkz. REST-197/3 - overrideAllowNegative) - sayım
                        // otoritedir, fiziksel gerçek bir ayara tabi olamaz.
                        await _inventoryManager.ConsumeStockAsync(
                            ingredient.Id, -diff, definition.BaseUnit.Code, StockTransactionType.Adjustment,
                            referenceNumber: stockCount.CountNumber, notes: L["Note:StockCountShortage"].Value,
                            overrideAllowNegative: true, overrideBranchFreeze: true);
                    }
                }
            }

            // bkz. REST-208 (6): düzeltme hareketleri ÖNCE, dondurmanın kalkması SONRA - aynı
            // ambient UOW içinde, yeni bir transaction açmadan (InventoryManager.
            // ConsumeStockOnceAsync'teki "art arda autoSave:true" konvansiyonuyla aynı). Approve'a
            // yalnızca Counting'den geçilebildiğinden (durum makinesi), tam sayım StartAsync'ten
            // geçmiş ve donmuş OLMAK ZORUNDADIR - ekstra bir "wasCounting" kontrolüne gerek yok.
            if (stockCount.IsFullCount)
            {
                await _branchOperationStateManager.UnfreezeAsync(
                    stockCount.OrganizationUnitId, BranchFreezeReason.StockCount, stockCount.Id);
            }

            return await BuildDtoAsync(stockCount);
        }

        [Authorize(Policy = InventoryPermissions.StockCounts.Cancel)]
        public async Task<StockCountDto> CancelAsync(Guid id)
        {
            var stockCount = await _stockCountRepository.GetAsync(id);

            // bkz. REST-208 (2): Cancel hem Taslak'tan hem Sayımda'dan çağrılabilir. Taslak'tan
            // iptal edilen tam sayım HİÇ dondurulmamıştır (dondurma yalnızca StartAsync'te olur) -
            // bu durumda Unfreeze çağırmak BranchOperationState satırı yokken EntityNotFoundException
            // fırlatırdı. Mutasyondan ÖNCEKİ durumu yakalayıp yalnızca gerçekten donmuş (Counting'ten
            // gelen) oturumlarda unfreeze ediyoruz.
            var wasCounting = stockCount.Status == StockCountStatus.Counting;

            stockCount.Cancel();

            await _stockCountRepository.UpdateAsync(stockCount, autoSave: true);

            if (stockCount.IsFullCount && wasCounting)
            {
                await _branchOperationStateManager.UnfreezeAsync(
                    stockCount.OrganizationUnitId, BranchFreezeReason.StockCount, stockCount.Id);
            }

            return await BuildDtoAsync(stockCount);
        }

        /* ========================================
         * PRIVATE HELPERS
         * ======================================== */

        /// <summary>bkz. PurchaseOrderAppService.GenerateOrderNumberAsync - aynı basit şube+gün sıra numarası deseni.</summary>
        private async Task<string> GenerateCountNumberAsync(Guid organizationUnitId)
        {
            var today = Clock.Now.Date;
            var todaysCount = await _stockCountRepository.GetCountForDateAsync(today);
            var branchCode = await GetBranchCodeAsync(organizationUnitId);

            return $"SC-{branchCode}-{today:yyyyMMdd}-{(todaysCount + 1):D3}";
        }

        private async Task<string> GetBranchCodeAsync(Guid organizationUnitId)
        {
            var organizationUnit = await _organizationUnitRepository.GetAsync(organizationUnitId);
            return OrganizationUnit.GetLastUnitCode(organizationUnit.Code);
        }

        private async Task<StockCountDto> BuildDtoAsync(StockCount stockCount)
        {
            var ingredientIds = stockCount.Lines.Select(l => l.IngredientId).ToList();

            var ingredients = ingredientIds.Count == 0
                ? new Dictionary<Guid, Ingredient>()
                : (await _ingredientRepository.GetListAsync(i => ingredientIds.Contains(i.Id))).ToDictionary(i => i.Id);

            var definitionIds = ingredients.Values.Select(i => i.IngredientDefinitionId).Distinct().ToList();
            var definitions = definitionIds.Count == 0
                ? new Dictionary<Guid, IngredientDefinition>()
                : (await _definitionRepository.GetListAsync(d => definitionIds.Contains(d.Id))).ToDictionary(d => d.Id);

            // bkz. REST-212 - sorgu en erken olasi referanstan (oturumun SnapshotTime'i, T0) baslar;
            // asil karsilastirma asagida SATIR bazinda kendi referansiyla (CountedAt varsa o, yoksa
            // T0) yapilir - boylece T0->Tc arasi (artik dogru sekilde absorbe edilen) bir hareket
            // sayilmis bir satirda YANLIS ALARM uretmez.
            var latestActivityByIngredient = stockCount.SnapshotTime.HasValue
                ? await _stockTransactionRepository.GetLatestActivityTimeByIngredientAsync(ingredientIds, stockCount.SnapshotTime.Value)
                : new Dictionary<Guid, DateTime>();

            var dto = ObjectMapper.Map<StockCount, StockCountDto>(stockCount);

            // bkz. REST-211 - kritik bulgu: sayan kisi kendi girdigi ActualQuantity'yi zaten
            // bildiginden, TheoreticalQuantity gizlense bile Difference alanlari acik kalirsa
            // Theoretical = Actual - Difference ile geri hesaplanabilir - bu yuzden ucu birden
            // (TheoreticalQuantity, DifferenceQuantity, DifferenceAmount) maskelenir.
            var hiddenOuIds = await _stockVisibilityGuard.GetHiddenOrganizationUnitIdsAsync(new[] { stockCount.OrganizationUnitId });
            var hideSystemStock = hiddenOuIds.Contains(stockCount.OrganizationUnitId);

            dto.Lines = stockCount.Lines.Select(line =>
            {
                var lineDto = ObjectMapper.Map<StockCountLine, StockCountLineDto>(line);

                if (ingredients.TryGetValue(line.IngredientId, out var ingredient) &&
                    definitions.TryGetValue(ingredient.IngredientDefinitionId, out var definition))
                {
                    lineDto.IngredientDefinitionId = definition.Id;
                    lineDto.IngredientName = definition.Name;
                    lineDto.IngredientCode = definition.Code;
                    lineDto.BaseUnitCode = definition.BaseUnit.Code;
                }

                var lineReferenceTime = line.CountedAt ?? stockCount.SnapshotTime;
                lineDto.HasActivitySinceSnapshot = lineReferenceTime.HasValue
                    && latestActivityByIngredient.TryGetValue(line.IngredientId, out var latestActivity)
                    && latestActivity > lineReferenceTime.Value;

                if (hideSystemStock)
                {
                    lineDto.TheoreticalQuantity = null;
                    lineDto.DifferenceQuantity = null;
                    lineDto.DifferenceAmount = null;
                }

                return lineDto;
            }).ToList();

            dto.TotalDifferenceAmount = hideSystemStock ? null : dto.Lines.Sum(l => l.DifferenceAmount ?? 0);
            dto.HasAnyActivitySinceSnapshot = dto.Lines.Any(l => l.HasActivitySinceSnapshot);

            return dto;
        }
    }
}
