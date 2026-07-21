using Microsoft.AspNetCore.Authorization;
using Restaurant.Inventory.Entities;
using Restaurant.Products.Entities;
using Restaurant.Products.Services;
using Restaurant.Recipes.Dtos;
using Restaurant.Recipes.Permissions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;

namespace Restaurant.Recipes.Services
{
    public class RecipeAppService : AppService, IRecipeAppService
    {
        private readonly IRepository<Recipe, Guid> _recipeRepository;
        private readonly RecipeManager _recipeManager;

        // ✅ Cross-module repositories (Application layer'da)
        // IngredientDefinition: tenant geneli, şube bağlamından bağımsız her zaman çözülür
        // (isim/kod gösterimi ve birim doğrulaması için). Ingredient: o anki/erişilebilir
        // şubenin stok+maliyet kaydı (global OU filtresiyle otomatik daralır) - sadece maliyet
        // hesaplaması için gerekir.
        private readonly IRepository<IngredientDefinition, Guid> _ingredientDefinitionRepository;
        private readonly IRepository<Ingredient, Guid> _ingredientRepository;
        private readonly IRepository<Product, Guid> _productRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;

        // ✅ Cross-module domain service
        private readonly ProductManager _productManager;

        public RecipeAppService(
            IRepository<Recipe, Guid> recipeRepository,
            IRepository<IngredientDefinition, Guid> ingredientDefinitionRepository,
            IRepository<Ingredient, Guid> ingredientRepository,
            IRepository<Product, Guid> productRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            RecipeManager recipeManager,
            ProductManager productManager)
        {
            _recipeRepository = recipeRepository;
            _ingredientDefinitionRepository = ingredientDefinitionRepository;
            _ingredientRepository = ingredientRepository;
            _productRepository = productRepository;
            _organizationUnitRepository = organizationUnitRepository;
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
            var query = await _recipeRepository.GetQueryableAsync();

            // Filters
            if (input.ProductId.HasValue)
            {
                query = query.Where(r => r.ProductId == input.ProductId.Value);
            }

            if (input.IsActive.HasValue)
            {
                query = query.Where(r => r.IsActive == input.IsActive.Value);
            }

            if (input.OrganizationUnitId.HasValue)
            {
                // "Bu şubede kullanılabilir" = tenant geneli (null) + tam olarak bu şubeye özel
                var ouId = input.OrganizationUnitId.Value;
                query = query.Where(r => r.OrganizationUnitId == null || r.OrganizationUnitId == ouId);
            }

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                query = query.Where(r => r.Name.Contains(input.Filter));
            }

            // Count
            var totalCount = query.Count();

            // Sorting
            query = query.OrderBy(r => r.CreationTime);

            // Paging
            query = query.Skip(input.SkipCount).Take(input.MaxResultCount);

            var recipes = query.ToList();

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

            // 1a. Şubeye özel reçete isteniyorsa: OU var mı ve aynı kapsamda (tenant geneli veya
            // aynı şube) zaten aktif bir reçete var mı kontrol et - karışıklığı önler.
            await ValidateRecipeScopeAsync(input.ProductId, input.OrganizationUnitId);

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
                    throw new Volo.Abp.BusinessException(
                        code: "Recipe:InvalidUnit",
                        message: $"Unit '{itemDto.UnitCode}' is not valid for '{definition.Name}'"
                    );
                }
            }

            // 4. Recipe entity oluştur
            var recipe = new Recipe(
                GuidGenerator.Create(),
                input.ProductId,
                input.PortionSize,
                input.PortionUnit,
                input.Name,
                input.OrganizationUnitId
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

            // 6. Domain validation
            _recipeManager.ValidateRecipeStructure(recipe);

            // 7. ✅ Maliyet hesaplama (cross-module orchestration, o anki şubenin stok kaydı üzerinden)
            var ingredientCosts = await BuildIngredientCostMapAsync(recipe, definitionDict);
            var costResult = _recipeManager.CalculateRecipeCost(recipe, ingredientCosts);

            // 8. ✅ Product maliyetini güncelle (cross-module) - SADECE tenant geneli reçete için.
            // Şubeye özel bir reçetenin maliyeti, tüm şubelerin paylaştığı tek Product.Cost alanını
            // ezmemeli; o reçetenin kendi maliyeti yalnızca CalculateCostAsync ile görüntülenir.
            if (recipe.OrganizationUnitId == null)
            {
                await _productManager.UpdateProductCostAsync(product.Id, costResult.CostPerPortion);
            }

            // 9. Persist
            await _recipeRepository.InsertAsync(recipe);

            // 10. Map to DTO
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

            // 2. ✅ Cross-module: Ingredient tanım validasyonu
            var definitionDict = await GetIngredientDefinitionsAsync(
                input.Items.Select(i => i.IngredientId));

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

            // 4. Domain validation
            _recipeManager.ValidateRecipeStructure(recipe);

            // 5. ✅ Maliyet hesaplama ve Product güncelleme (yalnızca tenant geneli reçete için)
            var ingredientCosts = await BuildIngredientCostMapAsync(recipe, definitionDict);
            var costResult = _recipeManager.CalculateRecipeCost(recipe, ingredientCosts);
            if (recipe.OrganizationUnitId == null)
            {
                await _productManager.UpdateProductCostAsync(recipe.ProductId, costResult.CostPerPortion);
            }

            // 6. Persist
            await _recipeRepository.UpdateAsync(recipe);

            return await MapToRecipeDtoWithDetailsAsync(recipe);
        }

        [Authorize(Policy = RecipePermissions.Recipes.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            var recipe = await _recipeRepository.GetAsync(id);

            await _recipeRepository.DeleteAsync(recipe);

            // Reçete silindiğinde ürünün son hesaplanan maliyeti artık geçersiz (bayat) kalmasın -
            // ama yalnızca silinen tenant geneli reçeteyse (Product.Cost zaten sadece ondan besleniyor).
            if (recipe.OrganizationUnitId == null)
            {
                await _productManager.ClearProductCostAsync(recipe.ProductId);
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

            // ✅ Cross-module: Ingredient tanımlarını çek
            var ingredientDefinitionIds = _recipeManager.GetRequiredIngredients(recipe).Keys.ToList();
            var definitionDict = await GetIngredientDefinitionsAsync(ingredientDefinitionIds);

            // ✅ Ingredient cost map oluştur (o anki şubenin stok kaydı üzerinden)
            var ingredientCosts = await BuildIngredientCostMapAsync(recipe, definitionDict);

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

        [Authorize(Policy = RecipePermissions.Recipes.UpdateProductCostFromRecipe)]
        public async Task UpdateProductCostFromRecipeAsync(Guid recipeId)
        {
            var recipe = await _recipeRepository.GetAsync(recipeId);

            if (recipe.OrganizationUnitId != null)
            {
                throw new BusinessException(
                    code: "Recipe:CannotSyncBranchSpecificRecipeCost",
                    message: "Only the tenant-wide recipe's cost can be applied to the shared Product cost"
                );
            }

            var costDto = await CalculateCostAsync(recipeId);

            await _productManager.UpdateProductCostAsync(
                costDto.ProductId,
                costDto.CostPerPortion
            );
        }

        /* ========================================
         * PRIVATE HELPERS
         * ======================================== */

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
                    throw new BusinessException(
                        code: "Recipe:OrganizationUnitNotFound",
                        message: $"Organization unit {organizationUnitId.Value} not found"
                    );
                }
            }

            var duplicateExists = await _recipeRepository.AnyAsync(r =>
                r.ProductId == productId &&
                r.OrganizationUnitId == organizationUnitId &&
                r.IsActive &&
                (excludeRecipeId == null || r.Id != excludeRecipeId));

            if (duplicateExists)
            {
                throw new BusinessException(
                    code: "Recipe:DuplicateActiveRecipeForScope",
                    message: organizationUnitId.HasValue
                        ? "This branch already has an active recipe for this product"
                        : "This product already has an active tenant-wide recipe"
                );
            }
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
                throw new BusinessException(
                    code: "Recipe:InvalidIngredients",
                    message: "Some ingredients do not exist"
                );
            }

            return definitions.ToDictionary(d => d.Id);
        }

        /// <summary>
        /// ✅ Cross-module orchestration: Recipe -> Ingredient cost map.
        /// Reçete tenant geneli olsa da maliyet, o anki (ambient) OrganizationUnit bağlamındaki
        /// stok kaydı üzerinden hesaplanır - bu sorgu, IMultiOrganizationUnit global filtresi
        /// sayesinde otomatik olarak doğru şubeye daralır (bkz. OrganizationUnitFilteredDbContext).
        /// İlgili şubede stoklanmayan malzemeler için ham exception yerine anlamlı bir
        /// BusinessException fırlatılır (önceki davranış: KeyNotFoundException/InvalidOperationException).
        /// </summary>
        private async Task<Dictionary<Guid, IngredientCostInfo>> BuildIngredientCostMapAsync(
            Recipe recipe,
            Dictionary<Guid, IngredientDefinition> definitionDict)
        {
            var definitionIds = recipe.Items.Select(i => i.IngredientId).Distinct().ToList();

            var stockItems = await _ingredientRepository.GetListAsync(i => definitionIds.Contains(i.IngredientDefinitionId));
            var stockByDefinitionId = stockItems
                .GroupBy(i => i.IngredientDefinitionId)
                .ToDictionary(g => g.Key, g => g.First());

            var missingIds = definitionIds.Except(stockByDefinitionId.Keys).ToList();
            if (missingIds.Any())
            {
                var missingNames = missingIds.Select(missingId =>
                    definitionDict.TryGetValue(missingId, out var d) ? d.Name : missingId.ToString());

                throw new BusinessException(
                    code: "Recipe:IngredientNotStockedInCurrentBranch",
                    message: $"The following ingredients are not stocked in the current organization unit: {string.Join(", ", missingNames)}"
                );
            }

            var inactiveStock = stockByDefinitionId.Values.FirstOrDefault(s => !s.IsActive);
            if (inactiveStock != null)
            {
                var name = definitionDict.TryGetValue(inactiveStock.IngredientDefinitionId, out var d) ? d.Name : inactiveStock.IngredientDefinitionId.ToString();

                throw new BusinessException(
                    code: "Recipe:InactiveIngredient",
                    message: $"Ingredient '{name}' is inactive"
                );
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
            if (recipe.OrganizationUnitId.HasValue)
            {
                var organizationUnit = await _organizationUnitRepository.FindAsync(recipe.OrganizationUnitId.Value);
                organizationUnitName = organizationUnit?.DisplayName;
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
                OrganizationUnitId = recipe.OrganizationUnitId,
                OrganizationUnitName = organizationUnitName,
                // Product.Cost yalnızca tenant geneli reçeteden beslenir (bkz. Create/UpdateAsync);
                // şubeye özel bir reçetenin gösterdiği maliyet bu paylaşılan alanla yanıltıcı
                // şekilde eşleşmemeli - o reçetenin kendi maliyeti CalculateCostAsync ile çekilmeli.
                CostPerPortion = recipe.OrganizationUnitId == null ? product.Cost : null,
                Currency = product.Currency,
                CreationTime = recipe.CreationTime,
                Items = recipe.Items.Select(item =>
                {
                    if (!definitionDict.TryGetValue(item.IngredientId, out var definition))
                    {
                        throw new BusinessException(
                            code: "Recipe:IngredientDefinitionNotFound",
                            message: $"Ingredient definition {item.IngredientId} referenced by recipe item {item.Id} no longer exists"
                        );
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
