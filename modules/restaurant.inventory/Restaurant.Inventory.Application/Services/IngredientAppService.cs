using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Dtos.IngredientDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Permissions;
using Restaurant.Inventory.Repositories;
using Restaurant.Inventory.Settings;
using Restaurant.Recipes.BackgroundJobs;
using Restaurant.Recipes.Repositories;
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
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Settings;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Ingredient (stok kaydı) ve tenant geneli IngredientDefinition (tanım) birlikte yönetilir.
    /// </summary>
    public class IngredientAppService : AppService, IIngredientAppService
    {
        private readonly IIngredientRepository _ingredientRepository;
        private readonly IIngredientDefinitionRepository _definitionRepository;
        private readonly ISupplierRepository _supplierRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly IStockBatchRepository _stockBatchRepository;
        private readonly IIngredientCostHistoryRepository _ingredientCostHistoryRepository;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly InventoryManager _inventoryManager;
        private readonly IRecipeRepository _recipeRepository;
        private readonly IBackgroundJobManager _backgroundJobManager;
        private readonly IDataFilter _dataFilter;
        private readonly IStockVisibilityGuard _stockVisibilityGuard;

        public IngredientAppService(
            IIngredientRepository ingredientRepository,
            IIngredientDefinitionRepository definitionRepository,
            ISupplierRepository supplierRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            IStockBatchRepository stockBatchRepository,
            IIngredientCostHistoryRepository ingredientCostHistoryRepository,
            ICurrentOrganizationUnit currentOu,
            InventoryManager inventoryManager,
            IRecipeRepository recipeRepository,
            IBackgroundJobManager backgroundJobManager,
            IDataFilter dataFilter,
            IStockVisibilityGuard stockVisibilityGuard)
        {
            _ingredientRepository = ingredientRepository;
            _definitionRepository = definitionRepository;
            _supplierRepository = supplierRepository;
            _organizationUnitRepository = organizationUnitRepository;
            _stockBatchRepository = stockBatchRepository;
            _ingredientCostHistoryRepository = ingredientCostHistoryRepository;
            _currentOu = currentOu;
            _inventoryManager = inventoryManager;
            _recipeRepository = recipeRepository;
            _backgroundJobManager = backgroundJobManager;
            _dataFilter = dataFilter;
            _stockVisibilityGuard = stockVisibilityGuard;
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.View)]
        public async Task<IngredientDto> GetAsync(Guid id)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);
            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId, includeDetails: true);
            var dto = MapToIngredientDto(ingredient, definition);
            dto.OrganizationUnitIds = await GetOrganizationUnitIdsAsync(definition.Id);

            var hiddenOuIds = await _stockVisibilityGuard.GetHiddenOrganizationUnitIdsAsync(new[] { ingredient.OrganizationUnitId });
            if (hiddenOuIds.Contains(ingredient.OrganizationUnitId))
            {
                MaskSystemStock(dto);
            }

            return dto;
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.View)]
        public async Task<PagedResultDto<IngredientDto>> GetListAsync(GetIngredientListDto input)
        {
            var totalCount = await _ingredientRepository.GetCountWithDefinitionAsync(
                isActive: input.IsActive,
                isBelowReorderPoint: input.IsBelowReorderPoint,
                preferredSupplierId: input.PreferredSupplierId,
                filter: input.Filter);

            var results = await _ingredientRepository.GetListWithDefinitionAsync(
                isActive: input.IsActive,
                isBelowReorderPoint: input.IsBelowReorderPoint,
                preferredSupplierId: input.PreferredSupplierId,
                filter: input.Filter,
                sorting: input.Sorting,
                skipCount: input.SkipCount,
                maxResultCount: input.MaxResultCount);

            var dtos = results.Select(x => MapToIngredientDto(x.Ingredient, x.Definition)).ToList();

            var hiddenOuIds = await _stockVisibilityGuard.GetHiddenOrganizationUnitIdsAsync(
                results.Select(x => x.Ingredient.OrganizationUnitId).Distinct());

            if (hiddenOuIds.Count > 0)
            {
                foreach (var (dto, result) in dtos.Zip(results, (dto, result) => (dto, result)))
                {
                    if (hiddenOuIds.Contains(result.Ingredient.OrganizationUnitId))
                    {
                        MaskSystemStock(dto);
                    }
                }
            }

            return new PagedResultDto<IngredientDto>(totalCount, dtos);
        }

        public async Task<List<IngredientLookupDto>> GetLookupAsync()
        {
            var results = await _ingredientRepository.GetActiveListWithDefinitionAsync();

            return results.Select(x => new IngredientLookupDto
            {
                Id = x.Ingredient.Id,
                IngredientDefinitionId = x.Definition.Id,
                Name = x.Definition.Name,
                Code = x.Definition.Code,
                BaseUnitCode = x.Definition.BaseUnit.Code,
                UnitCost = x.Ingredient.UnitCost
            }).ToList();
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.View)]
        public async Task<List<LowStockIngredientDto>> GetLowStockListAsync()
        {
            var lowStockIngredients = await _inventoryManager.GetLowStockIngredientsAsync();

            if (!lowStockIngredients.Any())
            {
                return new List<LowStockIngredientDto>();
            }

            // Burada bir kalemin LİSTEDE YER ALMASI bile "bu malzeme kritik
            // seviyenin altında" bilgisini sızdırır; bu yüzden alan bazlı maskeleme değil,
            // donmuş şubeye ait kalemler tamamen çıkarılır.
            var hiddenOuIds = await _stockVisibilityGuard.GetHiddenOrganizationUnitIdsAsync(
                lowStockIngredients.Select(i => i.OrganizationUnitId).Distinct());

            if (hiddenOuIds.Count > 0)
            {
                lowStockIngredients = lowStockIngredients.Where(i => !hiddenOuIds.Contains(i.OrganizationUnitId)).ToList();
            }

            if (!lowStockIngredients.Any())
            {
                return new List<LowStockIngredientDto>();
            }

            var definitionIds = lowStockIngredients.Select(i => i.IngredientDefinitionId).Distinct().ToList();
            var definitions = await _definitionRepository.GetListAsync(d => definitionIds.Contains(d.Id));
            var definitionDict = definitions.ToDictionary(d => d.Id);

            var supplierIds = lowStockIngredients
                .Where(i => i.PreferredSupplierId.HasValue)
                .Select(i => i.PreferredSupplierId!.Value)
                .Distinct()
                .ToList();
            var supplierDict = supplierIds.Any()
                ? (await _supplierRepository.GetListAsync(s => supplierIds.Contains(s.Id))).ToDictionary(s => s.Id)
                : new Dictionary<Guid, Supplier>();

            return lowStockIngredients.Select(ingredient =>
            {
                var definition = definitionDict[ingredient.IngredientDefinitionId];
                var supplierName = ingredient.PreferredSupplierId.HasValue &&
                                    supplierDict.TryGetValue(ingredient.PreferredSupplierId.Value, out var supplier)
                    ? supplier.Title
                    : null;

                return new LowStockIngredientDto
                {
                    Id = ingredient.Id,
                    IngredientDefinitionId = definition.Id,
                    Name = definition.Name,
                    Code = definition.Code,
                    BaseUnitCode = definition.BaseUnit.Code,
                    CurrentStock = ingredient.CurrentStock,
                    ReorderPoint = ingredient.ReorderPoint,
                    TargetStockLevel = ingredient.TargetStockLevel,
                    SuggestedOrderQuantity = ingredient.CalculateSuggestedOrderQuantity(),
                    PreferredSupplierId = ingredient.PreferredSupplierId,
                    PreferredSupplierName = supplierName,
                    LeadTimeDays = ingredient.LeadTimeDays
                };
            }).ToList();
        }

        [Authorize(Policy = InventoryPermissions.StockBatches.View)]
        public async Task<List<ExpiringBatchDto>> GetExpiringBatchesAsync(int? withinDays = null)
        {
            var organizationUnitId = OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);
            var days = withinDays ?? await SettingProvider.GetAsync<int>(InventorySettings.ExpirationWarningDays);

            var batches = await _inventoryManager.GetExpiringBatchesAsync(organizationUnitId, days);

            if (batches.Count == 0)
            {
                return new List<ExpiringBatchDto>();
            }

            var ingredientIds = batches.Select(b => b.IngredientId).Distinct().ToList();
            var ingredients = (await _ingredientRepository.GetListAsync(i => ingredientIds.Contains(i.Id))).ToDictionary(i => i.Id);

            var definitionIds = ingredients.Values.Select(i => i.IngredientDefinitionId).Distinct().ToList();
            var definitions = (await _definitionRepository.GetListAsync(d => definitionIds.Contains(d.Id))).ToDictionary(d => d.Id);

            var today = Clock.Now.Date;

            return batches.Select(batch =>
            {
                var ingredient = ingredients[batch.IngredientId];
                var definition = definitions[ingredient.IngredientDefinitionId];

                return new ExpiringBatchDto
                {
                    Id = batch.Id,
                    IngredientId = ingredient.Id,
                    IngredientName = definition.Name,
                    IngredientCode = definition.Code,
                    BatchNumber = batch.BatchNumber,
                    ExpirationDate = batch.ExpirationDate!.Value,
                    Quantity = batch.Quantity,
                    BaseUnitCode = definition.BaseUnit.Code,
                    DaysUntilExpiration = (batch.ExpirationDate.Value - today).Days
                };
            }).ToList();
        }

        public async Task<List<IngredientDefinitionLookupDto>> GetDefinitionLookupAsync()
        {
            var definitions = await _definitionRepository.GetLookupListAsync();

            return definitions.Select(d => new IngredientDefinitionLookupDto
            {
                Id = d.Id,
                Name = d.Name,
                Code = d.Code,
                BaseUnitCode = d.BaseUnit.Code,
                PurchaseUnitCodes = d.GetPurchaseUnits().Select(u => u.Code).ToList(),
                RecipeUnitCodes = d.GetRecipeUnits().Select(u => u.Code).ToList()
            }).ToList();
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Create)]
        public async Task<IngredientDto> CreateAsync(CreateIngredientDto input)
        {
            // Code unique kontrolü (tenant geneli tanım)
            if (await _definitionRepository.AnyAsync(d => d.Code == input.Code))
                throw new BusinessException(InventoryErrorCodes.DuplicateIngredientCode)
                    .WithData("Code", input.Code);

            // Base unit oluştur
            var baseUnit = CreateUnitOfMeasure(input.BaseUnitCode);

            // Tanım oluştur
            var definition = new IngredientDefinition(
                GuidGenerator.Create(),
                input.Name,
                input.Code,
                baseUnit
            );

            definition.SetDescription(input.Description);

            // Alerjen/nutrisyon HAM malzemede tamamen elle girilir (bu tanım
            // hiçbir üretim reçetesinin çıktısı olamaz, henüz yeni oluşturuluyor).
            definition.SetAllergenInfo(
                AllergenTypeConverter.ToFlags(input.AllergenNames),
                input.CaloriesPerBaseUnit,
                input.ProteinPerBaseUnit,
                input.FatPerBaseUnit,
                input.CarbsPerBaseUnit);

            // Unit conversions ekle
            if (input.UnitConversions != null && input.UnitConversions.Any())
            {
                foreach (var conversionDto in input.UnitConversions)
                {
                    var alternativeUnit = CreateUnitOfMeasure(conversionDto.UnitCode);

                    definition.AddUnitConversion(
                        alternativeUnit,
                        conversionDto.ConversionFactor,
                        conversionDto.IsForPurchase,
                        conversionDto.IsForRecipe
                    );
                }
            }

            await _definitionRepository.InsertAsync(definition);

            var wastePercentage = input.WastePercentage
                ?? await SettingProvider.GetAsync<decimal>(InventorySettings.DefaultWasteRate);

            // Stok kaydı hangi şube(ler)de açılacak?
            List<Guid> targetOrganizationUnitIds;
            if (input.OrganizationUnitIds != null && input.OrganizationUnitIds.Any())
            {
                targetOrganizationUnitIds = input.OrganizationUnitIds.Distinct().ToList();

                var existingCount = await _organizationUnitRepository.CountAsync(
                    ou => targetOrganizationUnitIds.Contains(ou.Id));
                if (existingCount != targetOrganizationUnitIds.Count)
                {
                    throw new BusinessException(InventoryErrorCodes.OrganizationUnitNotFound);
                }
            }
            else if (_currentOu.Id.HasValue)
            {
                targetOrganizationUnitIds = new List<Guid> { _currentOu.Id.Value };
            }
            else
            {
                throw new BusinessException(SharedErrorCodes.CurrentNotSelected)
                    .WithData("Header", "X-OrganizationUnitId");
            }

            Ingredient? primaryStock = null;

            foreach (var organizationUnitId in targetOrganizationUnitIds)
            {
                // bkz. REST-345 - kart kimliği kutuyla aynı çıksın diye türetilir.
                var stock = await _inventoryManager.CreateOrRestoreIngredientAsync(definition.Id, organizationUnitId);

                stock.SetUnitCost(input.UnitCost, input.Currency);
                stock.SetReorderPoint(input.ReorderPoint);
                stock.SetTargetStockLevel(input.TargetStockLevel);
                stock.SetPreferredSupplier(input.PreferredSupplierId);
                stock.SetLeadTime(input.LeadTimeDays);
                stock.SetWasteRate(wastePercentage);

                await _ingredientRepository.UpdateAsync(stock);

                // Dönüş DTO'su için: mümkünse oluşturanın o anki şubesindeki kaydı tercih et,
                // yoksa ilk oluşturulanı kullan.
                if (primaryStock == null || (_currentOu.Id.HasValue && organizationUnitId == _currentOu.Id.Value))
                {
                    primaryStock = stock;
                }
            }

            if (primaryStock == null)
            {
                return BuildIngredientDtoWithoutStock(definition, input, wastePercentage);
            }

            var dto = MapToIngredientDto(primaryStock, definition);
            dto.OrganizationUnitIds = targetOrganizationUnitIds;
            return dto;
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Update)]
        public async Task<IngredientDto> UpdateAsync(Guid id, UpdateIngredientDto input)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);
            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);

            // Tanım bilgilerini güncelle
            definition.SetName(input.Name);
            definition.SetDescription(input.Description);

            var oldAllergenTags = definition.AllergenTags;
            var oldCalories = definition.CaloriesPerBaseUnit;
            var oldProtein = definition.ProteinPerBaseUnit;
            var oldFat = definition.FatPerBaseUnit;
            var oldCarbs = definition.CarbsPerBaseUnit;
            var newAllergenTags = AllergenTypeConverter.ToFlags(input.AllergenNames);

            definition.SetAllergenInfo(
                newAllergenTags, input.CaloriesPerBaseUnit, input.ProteinPerBaseUnit, input.FatPerBaseUnit, input.CarbsPerBaseUnit);

            var allergenInfoChanged =
                oldAllergenTags != newAllergenTags ||
                oldCalories != input.CaloriesPerBaseUnit ||
                oldProtein != input.ProteinPerBaseUnit ||
                oldFat != input.FatPerBaseUnit ||
                oldCarbs != input.CarbsPerBaseUnit;

            // Unit conversions güncelle
            if (input.UnitConversions != null)
            {
                var conversionsBefore = ConsumptionSignature(definition);
                var existingConversions = definition.UnitConversions.ToList();
                foreach (var existing in existingConversions)
                {
                    definition.RemoveUnitConversion(existing.AlternativeUnit.Code);
                }

                foreach (var conversionDto in input.UnitConversions)
                {
                    var alternativeUnit = CreateUnitOfMeasure(conversionDto.UnitCode);

                    definition.AddUnitConversion(
                        alternativeUnit,
                        conversionDto.ConversionFactor,
                        conversionDto.IsForPurchase,
                        conversionDto.IsForRecipe
                    );
                }

                // Form dönüşümleri her kaydedişte silip yeniden ekler; yalnız gerçekten değiştiyse
                // işaretlenir, yoksa merkezdeki her form kaydı kutunun satışlarını reddettirirdi.
                if (!conversionsBefore.SequenceEqual(ConsumptionSignature(definition)))
                {
                    definition.MarkConsumptionChanged(Clock.Now);
                }
            }

            await _definitionRepository.UpdateAsync(definition);

            if (allergenInfoChanged)
            {
                // Bu tanımı (doğrudan Item olarak veya stoklanan alt reçete
                // olarak) kullanan üst üretim reçetelerinin alerjen/nutrisyon bilgisi asenkron
                // yeniden hesaplanır.
                await _backgroundJobManager.EnqueueAsync(
                    new RecalculateIngredientAllergenInfoJobArgs
                    {
                        IngredientDefinitionIds = new List<Guid> { definition.Id }
                    });
            }

            var wastePercentage = input.WastePercentage
                ?? await SettingProvider.GetAsync<decimal>(InventorySettings.DefaultWasteRate);
            var targetOrganizationUnitIds = await ResolveUpdateOrganizationUnitIdsAsync(ingredient, input.OrganizationUnitIds);
            List<Ingredient> targetStocks;

            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var existingStocks = await _ingredientRepository.GetListAsync(
                    stock => stock.IngredientDefinitionId == ingredient.IngredientDefinitionId);
                var existingByOrganizationUnit = existingStocks.ToDictionary(stock => stock.OrganizationUnitId);

                foreach (var removedStock in existingStocks.Where(
                             stock => !targetOrganizationUnitIds.Contains(stock.OrganizationUnitId)))
                {
                    await _ingredientRepository.DeleteAsync(removedStock);
                }

                targetStocks = new List<Ingredient>();
                foreach (var organizationUnitId in targetOrganizationUnitIds)
                {
                    if (!existingByOrganizationUnit.TryGetValue(organizationUnitId, out var stock))
                    {
                        // bkz. REST-345 - listeden çıkarılıp geri eklenen şubenin silinmiş kartı
                        // aynı türetilmiş kimlikle canlanır. Maliyet burada yazılır: yeni açılan
                        // kart aşağıda "maliyet değişti" sayılıp maliyet geçmişi üretmemeli.
                        stock = await _inventoryManager.CreateOrRestoreIngredientAsync(definition.Id, organizationUnitId);
                        stock.SetUnitCost(input.UnitCost, input.Currency);
                    }

                    targetStocks.Add(stock);
                }

                var costChanged = false;
                foreach (var stock in targetStocks)
                {
                    var oldUnitCost = stock.UnitCost;
                    stock.SetUnitCost(input.UnitCost, input.Currency);
                    stock.SetReorderPoint(input.ReorderPoint);
                    stock.SetTargetStockLevel(input.TargetStockLevel);
                    stock.SetPreferredSupplier(input.PreferredSupplierId);
                    stock.SetLeadTime(input.LeadTimeDays);
                    stock.SetWasteRate(wastePercentage);

                    if (oldUnitCost != input.UnitCost)
                    {
                        costChanged = true;
                        await _ingredientCostHistoryRepository.InsertAsync(
                            new IngredientCostHistory(
                                GuidGenerator.Create(),
                                stock.Id,
                                stock.IngredientDefinitionId,
                                oldUnitCost,
                                input.UnitCost,
                                input.Currency,
                                stock.OrganizationUnitId,
                                referenceNumber: null,
                                transactionType: null),
                            autoSave: true);
                    }

                    await _ingredientRepository.UpdateAsync(stock);
                }

                if (costChanged)
                {
                    await _backgroundJobManager.EnqueueAsync<RecalculateRecipeCostsJobArgs>(new RecalculateRecipeCostsJobArgs
                    {
                        IngredientDefinitionIds = new List<Guid> { ingredient.IngredientDefinitionId }
                    });
                }
            }

            var responseStock = targetStocks.FirstOrDefault(stock => stock.Id == ingredient.Id) ?? targetStocks[0];
            var response = MapToIngredientDto(responseStock, definition);
            response.OrganizationUnitIds = targetOrganizationUnitIds;
            return response;
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);

            var activeRecipes = await _recipeRepository.GetListByIngredientDefinitionIdAsync(
                ingredient.IngredientDefinitionId,
                isActive: true,
                organizationUnitId: ingredient.OrganizationUnitId);

            if (activeRecipes.Count > 0)
            {
                throw new BusinessException(InventoryErrorCodes.IngredientUsedInActiveRecipe)
                    .WithData("IngredientId", id)
                    .WithData("RecipeNames", string.Join(", ", activeRecipes.Select(r => r.Name ?? r.Id.ToString())));
            }

            await _ingredientRepository.DeleteAsync(id);
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Activate)]
        public async Task<IngredientDto> ActivateAsync(Guid id)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);
            ingredient.Activate();
            await _ingredientRepository.UpdateAsync(ingredient);

            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);
            return MapToIngredientDto(ingredient, definition);
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Deactivate)]
        public async Task<IngredientDto> DeactivateAsync(Guid id)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);
            ingredient.Deactivate();
            await _ingredientRepository.UpdateAsync(ingredient);

            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);
            return MapToIngredientDto(ingredient, definition);
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Update)]
        public async Task<IngredientDto> AddUnitConversionAsync(Guid id, CreateIngredientUnitConversionDto input)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);
            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);

            var alternativeUnit = CreateUnitOfMeasure(input.UnitCode);

            definition.AddUnitConversion(
                alternativeUnit,
                input.ConversionFactor,
                input.IsForPurchase,
                input.IsForRecipe
            );
            definition.MarkConsumptionChanged(Clock.Now);

            await _definitionRepository.UpdateAsync(definition);

            return MapToIngredientDto(ingredient, definition);
        }

        [Authorize(Policy = InventoryPermissions.Ingredients.Update)]
        public async Task<IngredientDto> RemoveUnitConversionAsync(Guid id, string unitCode)
        {
            var ingredient = await _ingredientRepository.GetAsync(id);
            var definition = await _definitionRepository.GetAsync(ingredient.IngredientDefinitionId);

            var conversionsBefore = ConsumptionSignature(definition);
            definition.RemoveUnitConversion(unitCode);
            if (!conversionsBefore.SequenceEqual(ConsumptionSignature(definition)))
            {
                definition.MarkConsumptionChanged(Clock.Now);
            }

            await _definitionRepository.UpdateAsync(definition);

            return MapToIngredientDto(ingredient, definition);
        }

        #region Private Helpers
        /// <summary>
        /// Tüketim hesabını etkileyen dönüşüm bilgisi (birim kodu ve katsayı); kullanım bayrakları
        /// (alış/reçete) hesabı değiştirmediği için girmez (bkz. IngredientDefinition.ConsumptionChangedAt).
        /// Katsayılar DEĞER olarak karşılaştırılır: veritabanı ondalığı kendi ölçeğiyle döndürür
        /// (0.001 → 0.001000); metin karşılaştırması aynı dönüşümü "değişti" sayıp satışları reddettirirdi.
        /// </summary>
        private static List<(string Code, decimal Factor)> ConsumptionSignature(IngredientDefinition definition)
            => definition.UnitConversions
                .OrderBy(x => x.AlternativeUnit.Code, StringComparer.Ordinal)
                .Select(x => (x.AlternativeUnit.Code, x.ConversionFactor))
                .ToList();

        private IngredientDto MapToIngredientDto(Ingredient ingredient, IngredientDefinition definition)
        {
            var dto = ObjectMapper.Map<Ingredient, IngredientDto>(ingredient);

            dto.IngredientDefinitionId = definition.Id;
            dto.Name = definition.Name;
            dto.Code = definition.Code;
            dto.Description = definition.Description;
            dto.BaseUnitCode = definition.BaseUnit.Code;
            dto.BaseUnitName = definition.BaseUnit.Name;
            dto.BaseUnitType = (int)definition.BaseUnit.Type;
            dto.UnitConversions = ObjectMapper.Map<List<IngredientUnitConversion>, List<IngredientUnitConversionDto>>(
                definition.UnitConversions.ToList());
            dto.AllergenNames = AllergenTypeConverter.ToNames(definition.AllergenTags);
            dto.CaloriesPerBaseUnit = definition.CaloriesPerBaseUnit;
            dto.ProteinPerBaseUnit = definition.ProteinPerBaseUnit;
            dto.FatPerBaseUnit = definition.FatPerBaseUnit;
            dto.CarbsPerBaseUnit = definition.CarbsPerBaseUnit;

            return dto;
        }

        /// <summary>null ≠ 0 (bkz. ProductOrganizationUnit.Cost presedanı): gizliyken alanlar null'lanır.</summary>
        private static void MaskSystemStock(IngredientDto dto)
        {
            dto.CurrentStock = null;
            dto.TotalValue = null;
            dto.IsBelowReorderPoint = null;
        }

        private async Task<List<Guid>> GetOrganizationUnitIdsAsync(Guid ingredientDefinitionId)
        {
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var stocks = await _ingredientRepository.GetListAsync(
                    stock => stock.IngredientDefinitionId == ingredientDefinitionId);
                return stocks.Select(stock => stock.OrganizationUnitId).Distinct().OrderBy(id => id).ToList();
            }
        }

        private async Task<List<Guid>> ResolveUpdateOrganizationUnitIdsAsync(
            Ingredient ingredient,
            List<Guid>? requestedOrganizationUnitIds)
        {
            if (requestedOrganizationUnitIds == null)
            {
                return await GetOrganizationUnitIdsAsync(ingredient.IngredientDefinitionId);
            }

            var targetIds = requestedOrganizationUnitIds.Distinct().ToList();
            if (targetIds.Count == 0)
            {
                targetIds.Add(_currentOu.Id ?? ingredient.OrganizationUnitId);
            }

            var existingCount = await _organizationUnitRepository.CountAsync(ou => targetIds.Contains(ou.Id));
            if (existingCount != targetIds.Count)
            {
                throw new BusinessException(InventoryErrorCodes.OrganizationUnitNotFound);
            }

            return targetIds;
        }

        /// <summary>
        /// Tenant'ın henüz hiç şubesi olmadığı (ör. yeni oluşturulmuş tenant) edge-case'i için:
        /// sadece tanım oluştu, hiçbir şubede stok kaydı yok. Dönüş DTO'su input'taki değerlerle
        /// dolduruluyor, ancak Id/CreationTime gibi alanlar henüz var olmayan bir stok kaydına
        /// ait olamayacağından boş bırakılıyor.
        /// </summary>
        private IngredientDto BuildIngredientDtoWithoutStock(IngredientDefinition definition, CreateIngredientDto input, decimal wastePercentage)
        {
            return new IngredientDto
            {
                Id = Guid.Empty,
                IngredientDefinitionId = definition.Id,
                Name = definition.Name,
                Code = definition.Code,
                Description = definition.Description,
                BaseUnitCode = definition.BaseUnit.Code,
                BaseUnitName = definition.BaseUnit.Name,
                BaseUnitType = (int)definition.BaseUnit.Type,
                UnitConversions = ObjectMapper.Map<List<IngredientUnitConversion>, List<IngredientUnitConversionDto>>(
                    definition.UnitConversions.ToList()),
                AllergenNames = AllergenTypeConverter.ToNames(definition.AllergenTags),
                CaloriesPerBaseUnit = definition.CaloriesPerBaseUnit,
                ProteinPerBaseUnit = definition.ProteinPerBaseUnit,
                FatPerBaseUnit = definition.FatPerBaseUnit,
                CarbsPerBaseUnit = definition.CarbsPerBaseUnit,
                CurrentStock = 0,
                ReorderPoint = input.ReorderPoint,
                TargetStockLevel = input.TargetStockLevel,
                UnitCost = input.UnitCost,
                Currency = input.Currency,
                WastePercentage = wastePercentage,
                TotalValue = 0,
                IsBelowReorderPoint = false,
                PreferredSupplierId = input.PreferredSupplierId,
                LeadTimeDays = input.LeadTimeDays,
                IsActive = true,
                CreationTime = DateTime.UtcNow
            };
        }

        private UnitOfMeasure CreateUnitOfMeasure(string unitCode)
        {
            // Predefined units
            return unitCode.ToLowerInvariant() switch
            {
                "kg" => UnitOfMeasure.Kilogram,
                "g" => UnitOfMeasure.Gram,
                "lt" => UnitOfMeasure.Liter,
                "ml" => UnitOfMeasure.Milliliter,
                "pcs" => UnitOfMeasure.Piece,
                "package" => UnitOfMeasure.Package,
                "btl" => UnitOfMeasure.Bottle,
                "can" => UnitOfMeasure.Can,
                "portion" => UnitOfMeasure.Portion,
                _ => throw new BusinessException(InventoryErrorCodes.InvalidUnit)
                    .WithData("UnitCode", unitCode)
            };
        }

        #endregion
    }
}
