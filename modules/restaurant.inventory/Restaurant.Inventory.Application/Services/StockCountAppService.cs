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
using Restaurant.Shared.Sync;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Envanter sayımı uçları.
    /// Repository yazmaları autoSave:true ile yapılır.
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
        /// Yalnızca Taslak üretir; teorik stok ve maliyet StartAsync'te okunur.
        /// Kısmi sayımda kapsam ID'leri saklanır.
        /// </summary>
        [Authorize(Policy = InventoryPermissions.StockCounts.Create)]
        [SyncCommand("CreateStockCount", "StockCount", AggregateIdFromResult = true)]
        public async Task<StockCountDto> CreateAsync(CreateStockCountDto input)
        {
            if (!_currentOu.Id.HasValue)
            {
                throw new BusinessException(SharedErrorCodes.CurrentNotSelected)
                    .WithData("Header", "X-OrganizationUnitId");
            }

            // bkz. REST-321 - sayım belgesi açmak da şubeye yazmaktır: cutover kilidi ve şubenin
            // sahipliği burada sorulmazsa stok hareketi hiç oluşmadan başlık yazılırdı.
            await _branchOperationStateManager.EnsureBranchWritesAllowedAsync(_currentOu.Id.Value);

            if (await _stockCountRepository.HasOpenSessionAsync())
            {
                throw new BusinessException(InventoryErrorCodes.StockCountSessionAlreadyOpen);
            }

            var countNumber = ReplayContext.Operation is { } replay
                ? replay.SourceResult.GetProperty("countNumber").GetString()!
                : await GenerateCountNumberAsync(_currentOu.Id.Value);
            var stockCount = new StockCount(
                ReplayContext.Operation?.AggregateId ?? BranchCommandExecutionContext.Current?.AggregateId ?? GuidGenerator.Create(),
                _currentOu.Id.Value, countNumber, input.IsFullCount, input.Notes);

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
        /// Taslak'ı Sayımda'ya geçirir.
        /// Açık adisyon kontrolü, taze veri okuma ve tam sayımda şube dondurma tek UOW içindedir.
        /// </summary>
        [Authorize(Policy = InventoryPermissions.StockCounts.Start)]
        [SyncCommand("StartStockCount", "StockCount")]
        public async Task<StockCountDto> StartAsync(Guid id)
        {
            var stockCount = await _stockCountRepository.GetAsync(id);

            // bkz. REST-321 - sayımı başlatmak şubeyi DONDURUR; cutover kilitli ya da sahibi kutu
            // olan bir şubede bu, ikinci bir kilit sahibi yaratırdı.
            await _branchOperationStateManager.EnsureBranchWritesAllowedAsync(stockCount.OrganizationUnitId);

            // Order feature kapalıysa kontrol sessizce atlanır.
            // Hata fırlatmak sayımı gereksiz yere Order durumuna bağlardı.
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
            stockCount.Start(seeds, BranchCommandExecutionContext.Current?.OccurredAt ?? ReplayContext.GetOperationTime(Clock));

            await _stockCountRepository.UpdateAsync(stockCount, autoSave: true);

            if (stockCount.IsFullCount)
            {
                await _branchOperationStateManager.FreezeAsync(
                    stockCount.OrganizationUnitId, BranchFreezeReason.StockCount, stockCount.Id, CurrentUser.GetId());
            }

            var dto = await BuildDtoAsync(stockCount);

            // Sayım sırasında yoldaki mal görünmez; dışarıda tutulmalıdır.
            // Yanıt yalnızca StartAsync'te doldurulur.
            dto.InTransitTransferCount = await _stockTransferRepository.GetIncomingInTransitCountAsync(stockCount.OrganizationUnitId);
            dto.PendingGoodsReceiptCount = await _purchaseOrderRepository.GetCountByOrganizationUnitAsync(
                stockCount.OrganizationUnitId, (int)PurchaseOrderStatus.Sent);

            return dto;
        }

        [Authorize(Policy = InventoryPermissions.StockCounts.Update)]
        [SyncCommand("SetStockCountLine", "StockCount")]
        public async Task<StockCountDto> SetLineActualQuantityAsync(Guid id, Guid ingredientId, SetStockCountLineActualQuantityDto input)
        {
            var stockCount = await _stockCountRepository.GetAsync(id);

            // bkz. REST-321 - sayım satırı yazmak da şube yazmasıdır.
            await _branchOperationStateManager.EnsureBranchWritesAllowedAsync(stockCount.OrganizationUnitId);

            decimal? baseQuantity = null;
            decimal? theoreticalQuantityAtCountTime = null;
            if (input.Quantity.HasValue)
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);
                var unitCode = string.IsNullOrWhiteSpace(input.UnitCode) ? definition.BaseUnit.Code : input.UnitCode;

                baseQuantity = definition.ConvertToBaseUnit(input.Quantity.Value, unitCode);

                // Teorik değer T0'da değil, sayım anında taze okunur.
                // Böylece aradaki hareketler iki kez hesaba katılmaz.
                theoreticalQuantityAtCountTime = ingredient.CurrentStock;
            }

            stockCount.SetLineActualQuantity(ingredientId, baseQuantity, theoreticalQuantityAtCountTime,
                BranchCommandExecutionContext.Current?.OccurredAt ?? ReplayContext.GetOperationTime(Clock));

            await _stockCountRepository.UpdateAsync(stockCount, autoSave: true);

            return await BuildDtoAsync(stockCount);
        }

        [Authorize(Policy = InventoryPermissions.StockCounts.Approve)]
        [SyncCommand("ApproveStockCount", "StockCount")]
        public async Task<StockCountDto> ApproveAsync(Guid id)
        {
            var stockCount = await _stockCountRepository.GetAsync(id);

            stockCount.Approve(CurrentUser.GetId(), BranchCommandExecutionContext.Current?.OccurredAt ?? ReplayContext.GetOperationTime(Clock));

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

                    // Maliyet güncellenmez; unitCost bilerek geçilmez.
                    // Sayımın kendi Adjustment hareketleri dondurmaya takılmamalıdır.
                    if (diff > 0)
                    {
                        await _inventoryManager.AddStockAsync(
                            ingredient.Id, diff, definition.BaseUnit.Code, StockTransactionType.Adjustment,
                            unitCost: null, referenceNumber: stockCount.CountNumber, notes: L["Note:StockCountSurplus"].Value,
                            overrideBranchFreeze: true);
                    }
                    else
                    {
                        // Delta yazılır, mutlak atama yapılmaz.
                        // Sayım, negatif stok ayarını geçersiz kılar.
                        await _inventoryManager.ConsumeStockAsync(
                            ingredient.Id, -diff, definition.BaseUnit.Code, StockTransactionType.Adjustment,
                            referenceNumber: stockCount.CountNumber, notes: L["Note:StockCountShortage"].Value,
                            overrideAllowNegative: true, overrideBranchFreeze: true);
                    }
                }
            }

            // Düzeltme hareketleri önce, dondurma kaldırma sonra yapılır.
            // Approve yalnızca Counting durumundan geçilebilir.
            if (stockCount.IsFullCount)
            {
                await _branchOperationStateManager.UnfreezeAsync(
                    stockCount.OrganizationUnitId, BranchFreezeReason.StockCount, stockCount.Id);
            }

            return await BuildDtoAsync(stockCount);
        }

        [Authorize(Policy = InventoryPermissions.StockCounts.Cancel)]
        [SyncCommand("CancelStockCount", "StockCount")]
        public async Task<StockCountDto> CancelAsync(Guid id)
        {
            var stockCount = await _stockCountRepository.GetAsync(id);

            // Cancel hem Taslak'tan hem Sayımda'dan çağrılabilir.
            // Yalnızca gerçekten donmuş oturumlarda unfreeze edilir.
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

            // Sorgu en erken referanstan başlar; karşılaştırma satır bazında kendi zamanıyla yapılır.
            // Böylece aradaki hareketler yanlış alarm üretmez.
            var latestActivityByIngredient = stockCount.SnapshotTime.HasValue
                ? await _stockTransactionRepository.GetLatestActivityTimeByIngredientAsync(ingredientIds, stockCount.SnapshotTime.Value)
                : new Dictionary<Guid, DateTime>();

            var dto = ObjectMapper.Map<StockCount, StockCountDto>(stockCount);

            // Sayan kişi kendi girdiği ActualQuantity'yi zaten bildiği için,
            // teorik ve fark alanları birlikte maskelenir.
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
