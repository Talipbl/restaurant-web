using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Entities;
using Restaurant.Products.Entities;
using Restaurant.Products.Services;
using Restaurant.Recipes.Dtos;
using Restaurant.Recipes.Permissions;
using Restaurant.Recipes.Repositories;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;

namespace Restaurant.Recipes.Services
{
    public class RecipeAppService : AppService, IRecipeAppService
    {
        private readonly IRecipeRepository _recipeRepository;
        private readonly RecipeManager _recipeManager;

        // ✅ Cross-module repositories (Application layer'da)
        private readonly IRepository<IngredientDefinition, Guid> _ingredientDefinitionRepository;
        private readonly IRepository<Ingredient, Guid> _ingredientRepository;
        private readonly IRepository<Product, Guid> _productRepository;
        private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IDataFilter _dataFilter;

        // ✅ Cross-module domain service
        private readonly ProductManager _productManager;

        public RecipeAppService(
            IRecipeRepository recipeRepository,
            IRepository<IngredientDefinition, Guid> ingredientDefinitionRepository,
            IRepository<Ingredient, Guid> ingredientRepository,
            IRepository<Product, Guid> productRepository,
            IRepository<ProductOrganizationUnit, Guid> productOrganizationUnitRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            ICurrentOrganizationUnit currentOu,
            IDataFilter dataFilter,
            RecipeManager recipeManager,
            ProductManager productManager)
        {
            _recipeRepository = recipeRepository;
            _ingredientDefinitionRepository = ingredientDefinitionRepository;
            _ingredientRepository = ingredientRepository;
            _productRepository = productRepository;
            _productOrganizationUnitRepository = productOrganizationUnitRepository;
            _organizationUnitRepository = organizationUnitRepository;
            _currentOu = currentOu;
            _dataFilter = dataFilter;
            _recipeManager = recipeManager;
            _productManager = productManager;
        }

        public async Task<RecipeDto> GetAsync(Guid id)
        {
            var recipe = await _recipeRepository.GetAsync(id);

            return await MapToRecipeDtoWithDetailsAsync(recipe);
        }

        public async Task<PagedResultDto<RecipeDto>> GetListAsync(GetRecipeListDto input)
        {
            var totalCount = await _recipeRepository.GetCountAsync(
                productId: input.ProductId,
                isActive: input.IsActive,
                organizationUnitId: input.OrganizationUnitId,
                filter: input.Filter);

            var recipes = await _recipeRepository.GetListAsync(
                productId: input.ProductId,
                isActive: input.IsActive,
                organizationUnitId: input.OrganizationUnitId,
                filter: input.Filter,
                skipCount: input.SkipCount,
                maxResultCount: input.MaxResultCount);

            // Map to DTO with cross-module data
            var recipeDtos = new List<RecipeDto>();
            foreach (var recipe in recipes)
            {
                recipeDtos.Add(await MapToRecipeDtoWithDetailsAsync(recipe));
            }

            return new PagedResultDto<RecipeDto>(totalCount, recipeDtos);
        }

        [Authorize(Policy = RecipePermissions.Recipes.Create)]
        public async Task<RecipeDto> CreateAsync(CreateRecipeDto input)
        {
            // 1. Product varlığını kontrol et
            var product = await _productRepository.GetAsync(input.ProductId);

            // 1a. Reçete kapsamını belirle: varsayılan olarak o anki (ambient) şubeye özel;
            // tüm şubelerde geçerli (tenant geneli) istenirse ayrı bir yetki gerekir.
            var organizationUnitId = await ResolveOrganizationUnitScopeAsync(input.ApplyToAllOrganizationUnits);

            // 1b. Aynı kapsamda (tenant geneli veya aynı şube) zaten aktif bir reçete var mı
            // kontrol et - bir ürün için "hangi reçete geçerli" belirsizliğini önler.
            await ValidateRecipeScopeAsync(input.ProductId, organizationUnitId);

            // 2. ✅ Cross-module: Ingredient TANIMLARINI (tenant geneli) validate et
            var definitionDict = await GetIngredientDefinitionsAsync(
                input.Items.Select(i => i.IngredientId));

            // 3. ✅ Cross-module: birim kodlarını tanım üzerinden validate et
            foreach (var itemDto in input.Items)
            {
                var definition = definitionDict[itemDto.IngredientId];

                var validUnits = definition.GetRecipeUnits().Select(u => u.Code).ToList();

                if (!validUnits.Contains(itemDto.UnitCode))
                {
                    throw new BusinessException(RecipeErrorCodes.InvalidUnit)
                        .WithData("UnitCode", itemDto.UnitCode)
                        .WithData("IngredientName", definition.Name);
                }
            }

            // 4. Recipe entity oluştur
            var recipe = new Recipe(
                GuidGenerator.Create(),
                input.ProductId,
                input.PortionSize,
                input.PortionUnit,
                input.Name,
                organizationUnitId
            );

            recipe.SetDescription(input.Description);

            // 5. Items ekle
            foreach (var itemDto in input.Items)
            {
                recipe.AddItem(
                    itemDto.IngredientId,
                    itemDto.Quantity,
                    itemDto.UnitCode,
                    itemDto.Notes
                );
            }

            recipe.SetSubRecipes(input.SubrecipeIds ?? new List<Guid>());

            // 6. Domain validation (yalnızca yapısal - stok/maliyet kontrolü YOK, bkz. CalculateCostAsync)
            _recipeManager.ValidateRecipeStructure(recipe);

            // 7. Persist
            await _recipeRepository.InsertAsync(recipe);

            // 8. Map to DTO
            return await MapToRecipeDtoWithDetailsAsync(recipe);
        }

        [Authorize(Policy = RecipePermissions.Recipes.Update)]
        public async Task<RecipeDto> UpdateAsync(Guid id, UpdateRecipeDto input)
        {
            var recipe = await _recipeRepository.GetAsync(id);

            // 1. Temel bilgileri güncelle
            recipe.SetName(input.Name);
            recipe.SetDescription(input.Description);
            recipe.SetPortionSize(input.PortionSize, input.PortionUnit);
            recipe.SetSubRecipes(input.SubrecipeIds ?? new List<Guid>());

            // 2. ✅ Cross-module: Ingredient tanımlarının var olduğunu doğrula
            await GetIngredientDefinitionsAsync(input.Items.Select(i => i.IngredientId));

            // 3. Items'ları yeniden oluştur (basit yöntem: clear + add)
            recipe.ClearItems();

            foreach (var itemDto in input.Items)
            {
                recipe.AddItem(
                    itemDto.IngredientId,
                    itemDto.Quantity,
                    itemDto.UnitCode,
                    itemDto.Notes
                );
            }

            // 4. Domain validation (yalnızca yapısal - stok/maliyet kontrolü YOK, bkz. CalculateCostAsync)
            _recipeManager.ValidateRecipeStructure(recipe);

            // 5. Persist
            await _recipeRepository.UpdateAsync(recipe);

            return await MapToRecipeDtoWithDetailsAsync(recipe);
        }

        [Authorize(Policy = RecipePermissions.Recipes.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            var recipe = await _recipeRepository.GetAsync(id);

            await _recipeRepository.DeleteAsync(recipe);

            // Şubeye özel bir reçete silindiğinde o şubenin hesaplanan maliyeti artık geçersiz
            // (bayat) kalmasın. Tenant geneli reçete silindiğinde ise hangi şube(ler)in maliyeti bu
            // reçeteden geldiği izlenmediğinden güvenle temizlenemiyor - bilinen bir sınırlama;
            // gerekirse UpdateProductCostFromRecipeAsync başka bir reçeteyle yeniden senkronize edilmeli.
            if (recipe.OrganizationUnitId != Guid.Empty)
            {
                await _productManager.ClearProductCostForOrganizationUnitAsync(recipe.ProductId, recipe.OrganizationUnitId);
            }
        }

        [Authorize(Policy = RecipePermissions.Recipes.Activate)]
        public async Task<RecipeDto> ActivateAsync(Guid id)
        {
            var recipe = await _recipeRepository.GetAsync(id);
            recipe.Activate();
            await _recipeRepository.UpdateAsync(recipe);

            return await MapToRecipeDtoWithDetailsAsync(recipe);
        }

        [Authorize(Policy = RecipePermissions.Recipes.Deactivate)]
        public async Task<RecipeDto> DeactivateAsync(Guid id)
        {
            var recipe = await _recipeRepository.GetAsync(id);
            recipe.Deactivate();
            await _recipeRepository.UpdateAsync(recipe);

            return await MapToRecipeDtoWithDetailsAsync(recipe);
        }

        [Authorize(Policy = RecipePermissions.Recipes.CalculateCost)]
        public async Task<RecipeCostDto> CalculateCostAsync(Guid id)
        {
            var recipe = await _recipeRepository.GetAsync(id);

            return await CalculateCostInternalAsync(recipe, targetOrganizationUnitId: null);
        }

        /// <summary>
        /// Reçetenin maliyetini ilgili şube(ler)in ProductOrganizationUnit.Cost alanına yazar.
        /// - Şubeye özel reçete: yalnızca kendi şubesine senkronize edilir.
        /// - Tenant geneli reçete: stoku uygun olan HER şubede AYRI AYRI hesaplanır ve o şubenin
        ///   kaydına yazılır; stoku eksik/pasif olan şubeler hatasız atlanır (o şube daha sonra
        ///   stoklandığında tekrar senkronize edilebilir) - tek bir "referans şube" seçimi
        ///   belirsizliğini ortadan kaldırır.
        /// </summary>
        [Authorize(Policy = RecipePermissions.Recipes.UpdateProductCostFromRecipe)]
        public async Task UpdateProductCostFromRecipeAsync(Guid recipeId)
        {
            var recipe = await _recipeRepository.GetAsync(recipeId);

            if (recipe.OrganizationUnitId != Guid.Empty)
            {
                var costDto = await CalculateCostInternalAsync(recipe, recipe.OrganizationUnitId);

                await _productManager.UpdateProductCostForOrganizationUnitAsync(
                    costDto.ProductId,
                    recipe.OrganizationUnitId,
                    costDto.CostPerPortion,
                    costDto.Currency
                );

                return;
            }

            var organizationUnits = await _organizationUnitRepository.GetListAsync();

            foreach (var organizationUnit in organizationUnits)
            {
                RecipeCostDto costDto;
                try
                {
                    costDto = await CalculateCostInternalAsync(recipe, organizationUnit.Id);
                }
                catch (BusinessException ex) when (
                    ex.Code == RecipeErrorCodes.IngredientNotStockedInCurrentBranch ||
                    ex.Code == RecipeErrorCodes.InactiveIngredient)
                {
                    continue;
                }

                await _productManager.UpdateProductCostForOrganizationUnitAsync(
                    costDto.ProductId,
                    organizationUnit.Id,
                    costDto.CostPerPortion,
                    costDto.Currency
                );
            }
        }

        /* ========================================
         * PRIVATE HELPERS
         * ======================================== */

        /// <summary>
        /// Reçete kapsamını (scope) belirler. Varsayılan: o anki (ambient) şube - client'ın
        /// başka bir şube belirtmesine izin verilmez, sunucu her zaman ambient OU'yu kullanır.
        /// Tüm şubelerde geçerli (tenant geneli, Guid.Empty) istenirse ayrı bir yetki gerekir.
        /// </summary>
        private async Task<Guid?> ResolveOrganizationUnitScopeAsync(bool applyToAllOrganizationUnits)
        {
            if (applyToAllOrganizationUnits)
            {
                await AuthorizationService.CheckAsync(RecipePermissions.Recipes.CreateForAllOrganizationUnits);
                return null;
            }

            return OrganizationUnitContextGuard.GetRequiredCurrentOrganizationUnitId(_currentOu);
        }

        /// <summary>
        /// Şubeye özel reçete isteniyorsa OU'nun var olduğunu doğrular; ardından aynı kapsamda
        /// (tenant geneli veya aynı şube) zaten aktif bir reçete olup olmadığını kontrol eder -
        /// bir ürün için "hangi reçete geçerli" belirsizliğini önler.
        /// </summary>
        private async Task ValidateRecipeScopeAsync(Guid productId, Guid? organizationUnitId, Guid? excludeRecipeId = null)
        {
            if (organizationUnitId.HasValue)
            {
                var ouExists = await _organizationUnitRepository.AnyAsync(ou => ou.Id == organizationUnitId.Value);
                if (!ouExists)
                {
                    throw new BusinessException(RecipeErrorCodes.OrganizationUnitNotFound)
                        .WithData("OrganizationUnitId", organizationUnitId.Value);
                }
            }

            // Recipe.OrganizationUnitId non-nullable Guid - tenant geneli Guid.Empty ile temsil
            // ediliyor (bkz. Recipe ctor). "== organizationUnitId" (Guid? null) karşılaştırması
            // EF Core'da "IS NULL" SQL'ine çevrilip Guid.Empty'ye hiç eşleşmediğinden tenant geneli
            // reçeteler için duplicate kontrolü hiçbir zaman tetiklenmiyordu - normalize edilmiş
            // Guid ile karşılaştırıyoruz.
            var normalizedOrganizationUnitId = organizationUnitId ?? Guid.Empty;

            var duplicateExists = await _recipeRepository.AnyAsync(r =>
                r.ProductId == productId &&
                r.OrganizationUnitId == normalizedOrganizationUnitId &&
                r.IsActive &&
                (excludeRecipeId == null || r.Id != excludeRecipeId));

            if (duplicateExists)
            {
                throw new BusinessException(RecipeErrorCodes.DuplicateActiveRecipeForScope)
                    .WithData("Scope", organizationUnitId.HasValue ? L["BranchSpecific"] : L["TenantWide"]);
            }
        }

        /// <summary>
        /// CalculateCostAsync ve UpdateProductCostFromRecipeAsync'in paylaştığı hesaplama mantığı.
        /// targetOrganizationUnitId null ise (tekil görüntüleme senaryosu) tenant geneli reçetede
        /// ambient/current OU kullanılır; verilirse (senkronizasyon senaryosu) o şube açıkça hedeflenir.
        /// </summary>
        private async Task<RecipeCostDto> CalculateCostInternalAsync(Recipe recipe, Guid? targetOrganizationUnitId)
        {
            // ✅ Cross-module: Ingredient tanımlarını çek
            var ingredientDefinitionIds = _recipeManager.GetRequiredIngredients(recipe).Keys.ToList();
            var definitionDict = await GetIngredientDefinitionsAsync(ingredientDefinitionIds);

            // ✅ Ingredient cost map oluştur (hedef şubenin ya da ambient şubenin stok kaydı üzerinden)
            var ingredientCosts = await BuildIngredientCostMapAsync(recipe, definitionDict, targetOrganizationUnitId);

            // Domain service: Maliyet hesaplama
            var costResult = _recipeManager.CalculateRecipeCost(recipe, ingredientCosts);

            // ✅ Cross-module: Product bilgisini çek
            var product = await _productRepository.GetAsync(recipe.ProductId);

            return new RecipeCostDto
            {
                RecipeId = recipe.Id,
                RecipeName = recipe.Name,
                ProductId = product.Id,
                ProductName = product.Name,
                TotalCost = costResult.TotalCost,
                CostPerPortion = costResult.CostPerPortion,
                Currency = costResult.Currency,
                ItemCosts = costResult.ItemCosts.Select(ic => new RecipeItemCostDto
                {
                    IngredientId = ic.IngredientId,
                    IngredientName = ic.IngredientName,
                    Quantity = ic.Quantity,
                    UnitCode = ic.UnitCode,
                    QuantityInBaseUnit = ic.QuantityInBaseUnit,
                    BaseUnitCode = ic.BaseUnitCode,
                    UnitCost = ic.UnitCost,
                    TotalCost = ic.TotalCost
                }).ToList()
            };
        }

        /// <summary>
        /// ✅ Cross-module: verilen ID'lerin tamamı için IngredientDefinition çeker (tenant geneli,
        /// şube bağlamından bağımsız). Eksik olan varsa Recipe:InvalidIngredients fırlatır.
        /// </summary>
        private async Task<Dictionary<Guid, IngredientDefinition>> GetIngredientDefinitionsAsync(IEnumerable<Guid> ingredientDefinitionIds)
        {
            var ids = ingredientDefinitionIds.Distinct().ToList();
            var definitions = await _ingredientDefinitionRepository.GetListAsync(d => ids.Contains(d.Id));

            if (definitions.Count != ids.Count)
            {
                throw new BusinessException(RecipeErrorCodes.InvalidIngredients);
            }

            return definitions.ToDictionary(d => d.Id);
        }

        /// <summary>
        /// ✅ Cross-module orchestration: Recipe -> Ingredient cost map.
        /// Hedef şube belirleme sırası: (1) reçete şubeye özelse HER ZAMAN kendi
        /// OrganizationUnitId'si - ambient bağlamdan bağımsız; (2) tenant geneli reçetede
        /// çağıranın verdiği targetOrganizationUnitId (senkronizasyon senaryosu); (3) hiçbiri
        /// yoksa o anki (ambient) OrganizationUnit bağlamı - IMultiOrganizationUnit global filtresi
        /// sayesinde sorgu otomatik daralır (bkz. OrganizationUnitFilteredDbContext).
        /// İlgili şubede stoklanmayan malzemeler için ham exception yerine anlamlı bir
        /// BusinessException fırlatılır (önceki davranış: KeyNotFoundException/InvalidOperationException).
        /// </summary>
        private async Task<Dictionary<Guid, IngredientCostInfo>> BuildIngredientCostMapAsync(
            Recipe recipe,
            Dictionary<Guid, IngredientDefinition> definitionDict,
            Guid? targetOrganizationUnitId = null)
        {
            var definitionIds = recipe.Items.Select(i => i.IngredientId).Distinct().ToList();

            var effectiveOrganizationUnitId = recipe.OrganizationUnitId != Guid.Empty
                ? recipe.OrganizationUnitId
                : targetOrganizationUnitId;

            List<Ingredient> stockItems;
            if (effectiveOrganizationUnitId.HasValue)
            {
                using (_dataFilter.Disable<IMultiOrganizationUnit>())
                {
                    stockItems = await _ingredientRepository.GetListAsync(
                        i => definitionIds.Contains(i.IngredientDefinitionId) &&
                             i.OrganizationUnitId == effectiveOrganizationUnitId.Value);
                }
            }
            else
            {
                stockItems = await _ingredientRepository.GetListAsync(i => definitionIds.Contains(i.IngredientDefinitionId));
            }

            var stockByDefinitionId = stockItems
                .GroupBy(i => i.IngredientDefinitionId)
                .ToDictionary(g => g.Key, g => g.First());

            var missingIds = definitionIds.Except(stockByDefinitionId.Keys).ToList();
            if (missingIds.Any())
            {
                var missingNames = missingIds.Select(missingId =>
                    definitionDict.TryGetValue(missingId, out var d) ? d.Name : missingId.ToString());

                throw new BusinessException(RecipeErrorCodes.IngredientNotStockedInCurrentBranch)
                    .WithData("Ingredients", string.Join(", ", missingNames));
            }

            var inactiveStock = stockByDefinitionId.Values.FirstOrDefault(s => !s.IsActive);
            if (inactiveStock != null)
            {
                var name = definitionDict.TryGetValue(inactiveStock.IngredientDefinitionId, out var d) ? d.Name : inactiveStock.IngredientDefinitionId.ToString();

                throw new BusinessException(RecipeErrorCodes.InactiveIngredient)
                    .WithData("IngredientName", name);
            }

            var costMap = new Dictionary<Guid, IngredientCostInfo>();

            foreach (var item in recipe.Items)
            {
                var definition = definitionDict[item.IngredientId];
                var stock = stockByDefinitionId[item.IngredientId];

                var conversionFactor = definition.ConvertToBaseUnit(1, item.UnitCode);

                costMap[item.IngredientId] = new IngredientCostInfo
                {
                    IngredientId = definition.Id,
                    IngredientName = definition.Name,
                    BaseUnitCode = definition.BaseUnit.Code,
                    UnitCost = stock.UnitCost,
                    ConversionFactor = conversionFactor,
                    Currency = stock.Currency,
                    WastePercentage = stock.WasteRate
                };
            }

            return costMap;
        }

        /// <summary>
        /// ✅ Cross-module mapping: Recipe entity -> RecipeDto (Product ve Ingredient TANIM verisiyle).
        /// İsim/kod gösterimi tenant geneli IngredientDefinition'dan gelir; bu sayede reçete hangi
        /// şube bağlamından görüntülenirse görüntülensin (maliyet hesaplamanın aksine) her zaman
        /// çözülebilir.
        /// </summary>
        private async Task<RecipeDto> MapToRecipeDtoWithDetailsAsync(Recipe recipe)
        {
            // ✅ Cross-module: Product bilgisini çek
            var product = await _productRepository.GetAsync(recipe.ProductId);

            // Reçetede bulunan alt reçete bilgilerini çek
            var subrecipes = JsonSerializer.Deserialize<List<Guid>>(recipe.Subrecipes) ?? new List<Guid>();
            var subrecipeItems = await _recipeRepository.GetListAsync(r => subrecipes.Contains(r.Id));

            // ✅ Cross-module: Ingredient tanım bilgilerini çek (tenant geneli)
            var ingredientDefinitionIds = recipe.Items.Select(i => i.IngredientId).ToList();
            var definitions = await _ingredientDefinitionRepository
                .GetListAsync(d => ingredientDefinitionIds.Contains(d.Id));

            var definitionDict = definitions.ToDictionary(d => d.Id);

            // ✅ Cross-module (Identity): şubeye özel reçeteler için şube adı
            string? organizationUnitName = null;
            if (recipe.OrganizationUnitId != Guid.Empty)
            {
                var organizationUnit = await _organizationUnitRepository.FindAsync(recipe.OrganizationUnitId);
                organizationUnitName = organizationUnit?.DisplayName;
            }

            // ✅ Cross-module: gösterilecek maliyet, reçete şubeye özelse kendi şubesinden,
            // tenant geneliyse o anki (ambient) şubenin ProductOrganizationUnit kaydından gelir -
            // artık tek bir paylaşılan Product.Cost yok, her şubenin kendi maliyeti var.
            var costOrganizationUnitId = recipe.OrganizationUnitId != Guid.Empty
                ? recipe.OrganizationUnitId
                : _currentOu.Id;

            decimal? costPerPortion = null;
            var currency = product.Currency;

            if (costOrganizationUnitId.HasValue)
            {
                using (_dataFilter.Disable<IMultiOrganizationUnit>())
                {
                    var productOrganizationUnit = await _productOrganizationUnitRepository.FirstOrDefaultAsync(
                        x => x.ProductId == product.Id && x.OrganizationUnitId == costOrganizationUnitId.Value);

                    costPerPortion = productOrganizationUnit?.Cost;
                    if (productOrganizationUnit?.Currency != null)
                    {
                        currency = productOrganizationUnit.Currency;
                    }
                }
            }

            return new RecipeDto
            {
                Id = recipe.Id,
                ProductId = recipe.ProductId,
                ProductName = product.Name, // Cross-module data
                Name = recipe.Name,
                Description = recipe.Description,
                PortionSize = recipe.PortionSize,
                PortionUnit = recipe.PortionUnit,
                IsActive = recipe.IsActive,
                // recipe.OrganizationUnitId non-nullable Guid - tenant geneli Guid.Empty ile
                // temsil ediliyor; DTO'da null olarak normalize ediyoruz (bkz. ValidateRecipeScopeAsync).
                OrganizationUnitId = recipe.OrganizationUnitId == Guid.Empty ? (Guid?)null : recipe.OrganizationUnitId,
                OrganizationUnitName = organizationUnitName,
                CostPerPortion = costPerPortion,
                Currency = currency,
                CreationTime = recipe.CreationTime,
                Items = recipe.Items.Select(item =>
                {
                    if (!definitionDict.TryGetValue(item.IngredientId, out var definition))
                    {
                        throw new BusinessException(RecipeErrorCodes.IngredientDefinitionNotFound)
                            .WithData("IngredientId", item.IngredientId)
                            .WithData("RecipeItemId", item.Id);
                    }

                    return new RecipeItemDto
                    {
                        Id = item.Id,
                        IngredientId = item.IngredientId,
                        IngredientName = definition.Name, // Cross-module
                        IngredientCode = definition.Code, // Cross-module
                        Quantity = item.Quantity,
                        UnitCode = item.UnitCode,
                        DisplayOrder = item.DisplayOrder,
                        Notes = item.Notes
                    };
                }).ToList(),
                Subrecipes = subrecipeItems.Select(sr => new RecipeDto
                {
                    Id = sr.Id,
                    ProductId = sr.ProductId,
                    Name = sr.Name,
                    Description = sr.Description,
                    PortionSize = sr.PortionSize,
                    PortionUnit = sr.PortionUnit,
                    IsActive = sr.IsActive,
                    CreationTime = sr.CreationTime
                }).ToList()
            };
        }
    }
}
