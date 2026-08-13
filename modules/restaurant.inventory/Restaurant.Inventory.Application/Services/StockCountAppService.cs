using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Dtos.StockCountDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Permissions;
using Restaurant.Inventory.Repositories;
using Restaurant.Shared;
using Restaurant.Shared.Data;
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
    /// Envanter sayımı (bkz. REST-146/164-167). Tüm repository yazma çağrıları autoSave:true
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

        public StockCountAppService(
            IStockCountRepository stockCountRepository,
            IIngredientRepository ingredientRepository,
            IRepository<IngredientDefinition, Guid> definitionRepository,
            IStockTransactionRepository stockTransactionRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            InventoryManager inventoryManager,
            ICurrentOrganizationUnit currentOu)
        {
            _stockCountRepository = stockCountRepository;
            _ingredientRepository = ingredientRepository;
            _definitionRepository = definitionRepository;
            _stockTransactionRepository = stockTransactionRepository;
            _organizationUnitRepository = organizationUnitRepository;
            _inventoryManager = inventoryManager;
            _currentOu = currentOu;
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

            List<IngredientWithDefinition> candidates;
            if (input.IsFullCount)
            {
                candidates = await _ingredientRepository.GetActiveListWithDefinitionAsync();
            }
            else
            {
                if (input.IngredientIds == null || input.IngredientIds.Count == 0)
                {
                    throw new BusinessException(InventoryErrorCodes.StockCountMustHaveAtLeastOneLine);
                }

                candidates = await _ingredientRepository.GetListWithDefinitionByIdsAsync(input.IngredientIds);
            }

            var countNumber = await GenerateCountNumberAsync(_currentOu.Id.Value);

            var stockCount = new StockCount(GuidGenerator.Create(), _currentOu.Id.Value, countNumber, input.IsFullCount, input.Notes);

            var seeds = candidates.Select(c => (c.Ingredient.Id, c.Ingredient.CurrentStock, c.Ingredient.UnitCost));
            stockCount.Start(seeds, Clock.Now);

            await _stockCountRepository.InsertAsync(stockCount, autoSave: true);

            return await BuildDtoAsync(stockCount);
        }

        [Authorize(Policy = InventoryPermissions.StockCounts.Update)]
        public async Task<StockCountDto> SetLineActualQuantityAsync(Guid id, Guid ingredientId, SetStockCountLineActualQuantityDto input)
        {
            var stockCount = await _stockCountRepository.GetAsync(id);

            decimal? baseQuantity = null;
            if (input.Quantity.HasValue)
            {
                var ingredient = await _ingredientRepository.GetAsync(ingredientId);
                var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);
                var unitCode = string.IsNullOrWhiteSpace(input.UnitCode) ? definition.BaseUnit.Code : input.UnitCode;

                baseQuantity = definition.ConvertToBaseUnit(input.Quantity.Value, unitCode);
            }

            stockCount.SetLineActualQuantity(ingredientId, baseQuantity);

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
                    if (diff > 0)
                    {
                        await _inventoryManager.AddStockAsync(
                            ingredient.Id, diff, definition.BaseUnit.Code, StockTransactionType.Adjustment,
                            unitCost: null, referenceNumber: stockCount.CountNumber, notes: L["Note:StockCountSurplus"].Value);
                    }
                    else
                    {
                        // REST-167 (1)+(3): DELTA yazılır (mutlak atama değil) ve AllowNegativeStock
                        // ayarı GEÇERSİZ KILINIR (bkz. REST-197/3 - overrideAllowNegative) - sayım
                        // otoritedir, fiziksel gerçek bir ayara tabi olamaz.
                        await _inventoryManager.ConsumeStockAsync(
                            ingredient.Id, -diff, definition.BaseUnit.Code, StockTransactionType.Adjustment,
                            referenceNumber: stockCount.CountNumber, notes: L["Note:StockCountShortage"].Value,
                            overrideAllowNegative: true);
                    }
                }
            }

            return await BuildDtoAsync(stockCount);
        }

        [Authorize(Policy = InventoryPermissions.StockCounts.Cancel)]
        public async Task<StockCountDto> CancelAsync(Guid id)
        {
            var stockCount = await _stockCountRepository.GetAsync(id);

            stockCount.Cancel();

            await _stockCountRepository.UpdateAsync(stockCount, autoSave: true);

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

            var activityIngredientIds = stockCount.SnapshotTime.HasValue
                ? (await _stockTransactionRepository.GetIngredientIdsWithActivitySinceAsync(ingredientIds, stockCount.SnapshotTime.Value)).ToHashSet()
                : new HashSet<Guid>();

            var dto = ObjectMapper.Map<StockCount, StockCountDto>(stockCount);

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

                lineDto.HasActivitySinceSnapshot = activityIngredientIds.Contains(line.IngredientId);

                return lineDto;
            }).ToList();

            dto.TotalDifferenceAmount = dto.Lines.Sum(l => l.DifferenceAmount ?? 0);
            dto.HasAnyActivitySinceSnapshot = dto.Lines.Any(l => l.HasActivitySinceSnapshot);

            return dto;
        }
    }
}
