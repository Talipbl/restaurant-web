using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Restaurant.Inventory.Dtos.ProductionOrderDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Permissions;
using Restaurant.Inventory.Repositories;
using Restaurant.Inventory.Settings;
using Restaurant.Recipes;
using Restaurant.Recipes.BackgroundJobs;
using Restaurant.Recipes.Repositories;
using Restaurant.Recipes.Services;
using Restaurant.Shared;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Settings;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Üretim/Prep hareketi (bkz. REST-175). CreateAsync tek işlemde: reçetenin (SubRecipes dahil,
    /// bkz. ExpandProductionRequirementsAsync) bileşen ihtiyacını fire ile brütleyerek hesaplar,
    /// stok yeterliliğini kontrol eder, bileşenleri InventoryManager.ConsumeStockAsync ile düşer,
    /// ara ürünü AddStockAsync ile stoğa ekler ve ProductionOrder belgesini kalıcı olarak kaydeder.
    /// Belge oluşturulduktan sonra DEĞİŞTİRİLEMEZ - GoodsReceipt ile aynı desen.
    /// </summary>
    public class ProductionOrderAppService : AppService, IProductionOrderAppService
    {
        private readonly IProductionOrderRepository _productionOrderRepository;
        private readonly IRecipeRepository _recipeRepository;
        private readonly RecipeManager _recipeManager;
        private readonly IIngredientRepository _ingredientRepository;
        private readonly IRepository<IngredientDefinition, Guid> _definitionRepository;
        private readonly InventoryManager _inventoryManager;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly ILogger<ProductionOrderAppService> _logger;
        private readonly IBackgroundJobManager _backgroundJobManager;
        private readonly IStockVisibilityGuard _stockVisibilityGuard;

        public ProductionOrderAppService(
            IProductionOrderRepository productionOrderRepository,
            IRecipeRepository recipeRepository,
            RecipeManager recipeManager,
            IIngredientRepository ingredientRepository,
            IRepository<IngredientDefinition, Guid> definitionRepository,
            InventoryManager inventoryManager,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            ICurrentOrganizationUnit currentOu,
            ILogger<ProductionOrderAppService> logger,
            IBackgroundJobManager backgroundJobManager,
            IStockVisibilityGuard stockVisibilityGuard)
        {
            _productionOrderRepository = productionOrderRepository;
            _recipeRepository = recipeRepository;
            _recipeManager = recipeManager;
            _ingredientRepository = ingredientRepository;
            _definitionRepository = definitionRepository;
            _inventoryManager = inventoryManager;
            _organizationUnitRepository = organizationUnitRepository;
            _currentOu = currentOu;
            _logger = logger;
            _backgroundJobManager = backgroundJobManager;
            _stockVisibilityGuard = stockVisibilityGuard;
        }

        [Authorize(Policy = InventoryPermissions.ProductionOrders.View)]
        public async Task<ProductionOrderDto> GetAsync(Guid id)
        {
            var productionOrder = await _productionOrderRepository.GetAsync(id);
            return await MapToDtoAsync(productionOrder);
        }

        [Authorize(Policy = InventoryPermissions.ProductionOrders.View)]
        public async Task<PagedResultDto<ProductionOrderDto>> GetListAsync(GetProductionOrderListDto input)
        {
            var totalCount = await _productionOrderRepository.GetCountAsync(input.RecipeId, input.FromDate, input.ToDate);

            var productionOrders = await _productionOrderRepository.GetListAsync(
                input.RecipeId, input.FromDate, input.ToDate, input.Sorting, input.SkipCount, input.MaxResultCount);

            var dtos = await MapToDtoListAsync(productionOrders);

            return new PagedResultDto<ProductionOrderDto>(totalCount, dtos);
        }

        [Authorize(Policy = InventoryPermissions.ProductionOrders.Create)]
        public async Task<List<ProducibleRecipeDto>> GetProducibleRecipesAsync()
        {
            var organizationUnitId = GetRequiredCurrentOrganizationUnitId();

            var recipes = await _recipeRepository.GetListAsync(isActive: true, organizationUnitId: organizationUnitId);
            var producible = recipes.Where(r => r.OutputIngredientDefinitionId.HasValue).ToList();

            if (producible.Count == 0)
            {
                return new List<ProducibleRecipeDto>();
            }

            var definitionIds = producible.Select(r => r.OutputIngredientDefinitionId!.Value).Distinct().ToList();
            var definitions = (await _definitionRepository.GetListAsync(d => definitionIds.Contains(d.Id))).ToDictionary(d => d.Id);

            return producible.Select(r => new ProducibleRecipeDto
            {
                Id = r.Id,
                Name = r.Name ?? r.Id.ToString(),
                PortionSize = r.PortionSize,
                PortionUnit = r.PortionUnit,
                OutputIngredientDefinitionId = r.OutputIngredientDefinitionId!.Value,
                OutputIngredientName = definitions.TryGetValue(r.OutputIngredientDefinitionId.Value, out var d) ? d.Name : r.OutputIngredientDefinitionId.Value.ToString()
            }).ToList();
        }

        [Authorize(Policy = InventoryPermissions.ProductionOrders.Create)]
        public async Task<List<ProductionRequirementDto>> PreviewAsync(PreviewProductionOrderDto input)
        {
            var organizationUnitId = GetRequiredCurrentOrganizationUnitId();

            var recipe = await _recipeRepository.GetAsync(input.RecipeId);
            EnsureRecipeIsProducible(recipe);

            var accumulator = new Dictionary<Guid, RequirementEntry>();
            await ExpandProductionRequirementsAsync(recipe, input.TargetQuantity, organizationUnitId, accumulator, new HashSet<Guid>(), depth: 0);

            return await BuildRequirementDtosAsync(accumulator, organizationUnitId);
        }

        [Authorize(Policy = InventoryPermissions.ProductionOrders.Create)]
        public async Task<ProductionOrderDto> CreateAsync(CreateProductionOrderDto input)
        {
            var organizationUnitId = GetRequiredCurrentOrganizationUnitId();

            var recipe = await _recipeRepository.GetAsync(input.RecipeId);
            EnsureRecipeIsProducible(recipe);

            var accumulator = new Dictionary<Guid, RequirementEntry>();
            await ExpandProductionRequirementsAsync(recipe, input.TargetQuantity, organizationUnitId, accumulator, new HashSet<Guid>(), depth: 0);

            if (accumulator.Count == 0)
            {
                throw new BusinessException(RecipeErrorCodes.NoItems);
            }

            await EnsureStockAvailableAsync(accumulator);

            var outputIngredient = await _inventoryManager.GetOrCreateIngredientAsync(recipe.OutputIngredientDefinitionId!.Value, organizationUnitId);
            var productionNumber = await GenerateProductionNumberAsync(organizationUnitId);

            var productionOrder = new ProductionOrder(
                GuidGenerator.Create(),
                organizationUnitId,
                recipe.Id,
                recipe.OutputIngredientDefinitionId.Value,
                productionNumber,
                Clock.Now,
                input.TargetQuantity,
                input.ActualQuantity,
                recipe.PortionUnit,
                outputIngredient.Currency,
                input.Notes);

            foreach (var (definitionId, entry) in accumulator)
            {
                // bkz. REST-176: FEFO istenen miktarı birden fazla partiye bölebildiğinden birden
                // fazla StockTransaction dönebilir - değerleme partiden BAĞIMSIZ olduğundan
                // (KARAR 1) UnitCost hepsinde aynıdır, yalnızca miktar toplanır.
                var transactions = await _inventoryManager.ConsumeStockAsync(
                    entry.IngredientId,
                    entry.GrossQuantity,
                    entry.UnitCode,
                    StockTransactionType.Production,
                    referenceNumber: productionNumber,
                    notes: L["Note:ProductionComponent", productionNumber].Value);

                var lineUnitCost = transactions[0].UnitCost;
                var lineTotalCost = transactions.Sum(t => Math.Abs(t.Quantity)) * lineUnitCost;

                productionOrder.AddLine(definitionId, entry.UnitCode, entry.NetQuantity, entry.WasteRate, entry.GrossQuantity, lineUnitCost, lineTotalCost);
            }

            // bkz. ProductionOrder.UnitCost - AddLine çağrıları sırasında TotalComponentCost/ActualQuantity
            // olarak zaten güncel; AddStockAsync'e PortionUnit başına gerçek üretim maliyeti olarak geçilir.
            await _inventoryManager.AddStockAsync(
                outputIngredient.Id,
                input.ActualQuantity,
                recipe.PortionUnit,
                StockTransactionType.Production,
                unitCost: productionOrder.UnitCost,
                referenceNumber: productionNumber,
                notes: L["Note:ProductionOutput", productionNumber].Value);

            // bkz. REST-178: üretilen ara ürünün maliyeti değişti - asenkron yeniden hesabı tetikle.
            await _backgroundJobManager.EnqueueAsync<RecalculateRecipeCostsJobArgs>(new RecalculateRecipeCostsJobArgs
            {
                IngredientDefinitionIds = new List<Guid> { outputIngredient.IngredientDefinitionId }
            });

            await _productionOrderRepository.InsertAsync(productionOrder);

            return await MapToDtoAsync(productionOrder);
        }

        private static void EnsureRecipeIsProducible(Recipe recipe)
        {
            if (!recipe.OutputIngredientDefinitionId.HasValue)
            {
                throw new BusinessException(InventoryErrorCodes.RecipeNotStockTracked)
                    .WithData("RecipeId", recipe.Id);
            }
        }

        private Guid GetRequiredCurrentOrganizationUnitId()
        {
            if (!_currentOu.Id.HasValue)
            {
                throw new BusinessException(SharedErrorCodes.CurrentNotSelected)
                    .WithData("Header", "X-OrganizationUnitId");
            }

            return _currentOu.Id.Value;
        }

        private readonly record struct RequirementEntry(
            Guid IngredientId,
            decimal NetQuantity,
            decimal GrossQuantity,
            string UnitCode,
            decimal WasteRate);

        /// <summary>
        /// bkz. REST-175: bir reçetenin (numberOfPortions kadarının) ÜRETİM için bileşen ihtiyacını
        /// accumulator'a ÖZYİNELEMELİ olarak ekler - OrderLineFiredEventHandler.ExpandRecipeRequirementsAsync
        /// ile AYNI dal deseni (Phantom alt reçeteler kendi bileşenlerine patlatılır, Stoklanan alt
        /// reçeteler kendi stok kartına yaprak olarak eklenir) ile AYNIDIR, TEK FARKLA: burada HER
        /// yaprak (hem doğrudan Item hem stoklanan alt reçete bağlantısı) kendi branş Ingredient'inin
        /// WasteRate'i ile brütlenir (reçete miktarı NET kabul edilir - bkz. kabul kriteri). Satış anı
        /// tüketimi BİLEREK bu grosslama'yı uygulamaz (bkz. ExpandRecipeRequirementsAsync doc) - iki
        /// akış farklı iş kurallarına tabidir.
        /// ancestorPath/depth deseni RecipeAppService.EnsureNoCircularOrExcessiveDepthSubRecipeReferencesAsync
        /// ile AYNI sınırları paylaşır; Create/Update zaten yapısal olarak engellediğinden burası
        /// veri tutarsızlığına karşı SESSİZ bir son savunma hattıdır.
        /// </summary>
        private async Task ExpandProductionRequirementsAsync(
            Recipe recipe,
            decimal numberOfPortions,
            Guid organizationUnitId,
            Dictionary<Guid, RequirementEntry> accumulator,
            HashSet<Guid> ancestorPath,
            int depth)
        {
            const int maxDepth = 5;

            if (depth > maxDepth || !ancestorPath.Add(recipe.Id))
            {
                _logger.LogWarning(
                    "Recipe {RecipeId}: circular or excessively deep sub-recipe reference detected during production expansion; this branch was skipped.",
                    recipe.Id);
                return;
            }

            try
            {
                var quantities = _recipeManager.CalculateRequiredQuantities(recipe, numberOfPortions);
                var unitCodes = _recipeManager.GetRequiredIngredients(recipe);

                foreach (var (definitionId, netQuantity) in quantities)
                {
                    var unitCode = unitCodes[definitionId];
                    await AccumulateRequirementAsync(accumulator, definitionId, netQuantity, unitCode, organizationUnitId);
                }

                var multiplier = numberOfPortions / recipe.PortionSize;

                foreach (var link in recipe.SubRecipes)
                {
                    var quantityUsed = link.Quantity * multiplier;

                    // bkz. REST-202: phantom/stoklanan ayrımı artık linkte değil, referans verilen
                    // reçetenin KENDİ OutputIngredientDefinitionId'sinde - tek doğruluk kaynağı.
                    var subRecipe = await _recipeRepository.GetAsync(link.SubRecipeId);

                    if (subRecipe.OutputIngredientDefinitionId.HasValue)
                    {
                        await AccumulateRequirementAsync(
                            accumulator, subRecipe.OutputIngredientDefinitionId.Value, quantityUsed, subRecipe.PortionUnit, organizationUnitId);
                    }
                    else
                    {
                        await ExpandProductionRequirementsAsync(subRecipe, quantityUsed, organizationUnitId, accumulator, ancestorPath, depth + 1);
                    }
                }
            }
            finally
            {
                ancestorPath.Remove(recipe.Id);
            }
        }

        private async Task AccumulateRequirementAsync(
            Dictionary<Guid, RequirementEntry> accumulator,
            Guid ingredientDefinitionId,
            decimal netQuantity,
            string unitCode,
            Guid organizationUnitId)
        {
            var ingredient = await _inventoryManager.GetOrCreateIngredientAsync(ingredientDefinitionId, organizationUnitId);

            var yieldFactor = 1 - (ingredient.WasteRate / 100m);
            if (yieldFactor <= 0)
            {
                throw new BusinessException(RecipeErrorCodes.InvalidWastePercentage)
                    .WithData("IngredientId", ingredientDefinitionId);
            }

            var grossQuantity = netQuantity / yieldFactor;

            accumulator[ingredientDefinitionId] = accumulator.TryGetValue(ingredientDefinitionId, out var existing)
                ? existing with { NetQuantity = existing.NetQuantity + netQuantity, GrossQuantity = existing.GrossQuantity + grossQuantity }
                : new RequirementEntry(ingredient.Id, netQuantity, grossQuantity, unitCode, ingredient.WasteRate);
        }

        private async Task EnsureStockAvailableAsync(Dictionary<Guid, RequirementEntry> accumulator)
        {
            if (await SettingProvider.GetAsync<bool>(InventorySettings.AllowNegativeStock))
            {
                return;
            }

            var requirements = accumulator.Values.ToDictionary(e => e.IngredientId, e => (e.GrossQuantity, e.UnitCode));
            var availability = await _inventoryManager.CheckStockAvailabilityAsync(requirements);

            var insufficientItems = availability
                .Where(x => !x.Value.IsAvailable)
                .Select(x => x.Key)
                .ToList();

            if (insufficientItems.Count > 0)
            {
                var ingredientNames = await _ingredientRepository.GetDefinitionNamesAsync(insufficientItems);

                throw new BusinessException(InventoryErrorCodes.BulkInsufficientStock)
                    .WithData("Ingredients", string.Join(", ", ingredientNames));
            }
        }

        private async Task<List<ProductionRequirementDto>> BuildRequirementDtosAsync(
            Dictionary<Guid, RequirementEntry> accumulator, Guid organizationUnitId)
        {
            if (accumulator.Count == 0)
            {
                return new List<ProductionRequirementDto>();
            }

            var requirements = accumulator.ToDictionary(kvp => kvp.Value.IngredientId, kvp => (kvp.Value.GrossQuantity, kvp.Value.UnitCode));
            var availability = await _inventoryManager.CheckStockAvailabilityAsync(requirements);

            var ingredientIds = accumulator.Values.Select(e => e.IngredientId).ToList();
            var ingredients = (await _ingredientRepository.GetListAsync(i => ingredientIds.Contains(i.Id))).ToDictionary(i => i.Id);

            var definitionIds = accumulator.Keys.ToList();
            var definitions = (await _definitionRepository.GetListAsync(d => definitionIds.Contains(d.Id))).ToDictionary(d => d.Id);

            // bkz. REST-211 - Preview tek ambient OU üzerinde çalışır, CreateAsync bu helper'ı hiç
            // çağırmaz (zaten sızıntı yok) - tek bir OU kontrolü tüm satırlara uygulanır.
            var hiddenOuIds = await _stockVisibilityGuard.GetHiddenOrganizationUnitIdsAsync(new[] { organizationUnitId });
            var hideSystemStock = hiddenOuIds.Contains(organizationUnitId);

            return accumulator.Select(kvp =>
            {
                var (definitionId, entry) = (kvp.Key, kvp.Value);
                var definition = definitions[definitionId];
                var ingredient = ingredients[entry.IngredientId];
                var stockInfo = availability[entry.IngredientId];

                return new ProductionRequirementDto
                {
                    IngredientDefinitionId = definitionId,
                    IngredientName = definition.Name,
                    UnitCode = entry.UnitCode,
                    NetQuantity = entry.NetQuantity,
                    WasteRate = entry.WasteRate,
                    GrossQuantity = entry.GrossQuantity,
                    CurrentStock = hideSystemStock ? null : stockInfo.CurrentStock,
                    IsStockSufficient = hideSystemStock ? null : stockInfo.IsAvailable,
                    EstimatedUnitCost = ingredient.UnitCost,
                    EstimatedTotalCost = stockInfo.RequiredStock * ingredient.UnitCost
                };
            }).ToList();
        }

        private async Task<string> GenerateProductionNumberAsync(Guid organizationUnitId)
        {
            var branchCode = await GetBranchCodeAsync(organizationUnitId);
            return $"PR-{branchCode}-{Clock.Now.Date:yyyyMMdd}{Guid.NewGuid().ToString("N")[..4].ToUpper()}";
        }

        private async Task<string> GetBranchCodeAsync(Guid organizationUnitId)
        {
            var organizationUnit = await _organizationUnitRepository.GetAsync(organizationUnitId);
            return OrganizationUnit.GetLastUnitCode(organizationUnit.Code);
        }

        private async Task<ProductionOrderDto> MapToDtoAsync(ProductionOrder productionOrder)
        {
            var dtos = await MapToDtoListAsync(new List<ProductionOrder> { productionOrder });
            return dtos[0];
        }

        private async Task<List<ProductionOrderDto>> MapToDtoListAsync(List<ProductionOrder> productionOrders)
        {
            if (productionOrders.Count == 0)
            {
                return new List<ProductionOrderDto>();
            }

            var recipeIds = productionOrders.Select(p => p.RecipeId).Distinct().ToList();
            var recipes = (await _recipeRepository.GetListAsync(r => recipeIds.Contains(r.Id))).ToDictionary(r => r.Id);

            var definitionIds = productionOrders.Select(p => p.OutputIngredientDefinitionId)
                .Concat(productionOrders.SelectMany(p => p.Lines.Select(l => l.IngredientDefinitionId)))
                .Distinct()
                .ToList();
            var definitions = (await _definitionRepository.GetListAsync(d => definitionIds.Contains(d.Id))).ToDictionary(d => d.Id);

            return productionOrders.Select(p => new ProductionOrderDto
            {
                Id = p.Id,
                ProductionNumber = p.ProductionNumber,
                OrganizationUnitId = p.OrganizationUnitId,
                RecipeId = p.RecipeId,
                RecipeName = recipes.TryGetValue(p.RecipeId, out var recipe) ? (recipe.Name ?? p.RecipeId.ToString()) : p.RecipeId.ToString(),
                OutputIngredientDefinitionId = p.OutputIngredientDefinitionId,
                OutputIngredientName = definitions.TryGetValue(p.OutputIngredientDefinitionId, out var outputDefinition) ? outputDefinition.Name : p.OutputIngredientDefinitionId.ToString(),
                ProducedAt = p.ProducedAt,
                TargetQuantity = p.TargetQuantity,
                ActualQuantity = p.ActualQuantity,
                YieldLossQuantity = p.YieldLossQuantity,
                PortionUnit = p.PortionUnit,
                UnitCost = p.UnitCost,
                TotalComponentCost = p.TotalComponentCost,
                Currency = p.Currency,
                Notes = p.Notes,
                CreationTime = p.CreationTime,
                Lines = p.Lines.Select(l => new ProductionOrderLineDto
                {
                    Id = l.Id,
                    IngredientDefinitionId = l.IngredientDefinitionId,
                    IngredientName = definitions.TryGetValue(l.IngredientDefinitionId, out var lineDefinition) ? lineDefinition.Name : l.IngredientDefinitionId.ToString(),
                    UnitCode = l.UnitCode,
                    NetQuantity = l.NetQuantity,
                    WasteRate = l.WasteRate,
                    GrossQuantity = l.GrossQuantity,
                    UnitCost = l.UnitCost,
                    TotalCost = l.TotalCost
                }).ToList()
            }).ToList();
        }
    }
}
