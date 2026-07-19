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
using Volo.Abp.Application.Dtos;
using Volo.Abp.Domain.Repositories;

namespace Restaurant.Recipes.Services
{
    public class RecipeAppService : AppService, IRecipeAppService
    {
        private readonly IRepository<Recipe, Guid> _recipeRepository;
        private readonly RecipeManager _recipeManager;

        // ✅ Cross-module repositories (Application layer'da)
        private readonly IRepository<Ingredient, Guid> _ingredientRepository;
        private readonly IRepository<Product, Guid> _productRepository;

        // ✅ Cross-module domain service
        private readonly ProductManager _productManager;

        public RecipeAppService(
            IRepository<Recipe, Guid> recipeRepository,
            IRepository<Ingredient, Guid> ingredientRepository,
            IRepository<Product, Guid> productRepository,
            RecipeManager recipeManager,
            ProductManager productManager)
        {
            _recipeRepository = recipeRepository;
            _ingredientRepository = ingredientRepository;
            _productRepository = productRepository;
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

            // 2. ✅ Cross-module: Ingredient'leri validate et
            var ingredientIds = input.Items.Select(i => i.IngredientId).Distinct().ToList();
            var ingredients = await _ingredientRepository.GetListAsync(i => ingredientIds.Contains(i.Id));

            if (ingredients.Count != ingredientIds.Count)
            {
                throw new Volo.Abp.BusinessException(
                    code: "Recipe:InvalidIngredients",
                    message: "Some ingredients do not exist"
                );
            }

            // 3. ✅ Cross-module: Ingredient unit code'larını validate et
            foreach (var itemDto in input.Items)
            {
                var ingredient = ingredients.First(i => i.Id == itemDto.IngredientId);

                if (!ingredient.IsActive)
                {
                    throw new Volo.Abp.BusinessException(
                        code: "Recipe:InactiveIngredient",
                        message: $"Ingredient '{ingredient.Name}' is inactive"
                    );
                }

                var validUnits = ingredient.GetRecipeUnits().Select(u => u.Code).ToList();
                validUnits.Add(ingredient.BaseUnit.Code);

                if (!validUnits.Contains(itemDto.UnitCode))
                {
                    throw new Volo.Abp.BusinessException(
                        code: "Recipe:InvalidUnit",
                        message: $"Unit '{itemDto.UnitCode}' is not valid for '{ingredient.Name}'"
                    );
                }
            }

            // 4. Recipe entity oluştur
            var recipe = new Recipe(
                GuidGenerator.Create(),
                input.ProductId,
                input.PortionSize,
                input.PortionUnit,
                input.Name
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

            // 7. ✅ Maliyet hesaplama (cross-module orchestration)
            var ingredientCosts = await BuildIngredientCostMapAsync(recipe, ingredients);
            var costResult = _recipeManager.CalculateRecipeCost(recipe, ingredientCosts);

            // 8. ✅ Product maliyetini güncelle (cross-module)
            await _productManager.UpdateProductCostAsync(product.Id, costResult.CostPerPortion);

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

            // 2. ✅ Cross-module: Ingredient validation
            var ingredientIds = input.Items.Select(i => i.IngredientId).Distinct().ToList();
            var ingredients = await _ingredientRepository.GetListAsync(i => ingredientIds.Contains(i.Id));

            if (ingredients.Count != ingredientIds.Count)
            {
                throw new Volo.Abp.BusinessException("Recipe:InvalidIngredients");
            }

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

            // 5. ✅ Maliyet hesaplama ve Product güncelleme
            var ingredientCosts = await BuildIngredientCostMapAsync(recipe, ingredients);
            var costResult = _recipeManager.CalculateRecipeCost(recipe, ingredientCosts);
            await _productManager.UpdateProductCostAsync(recipe.ProductId, costResult.CostPerPortion);

            // 6. Persist
            await _recipeRepository.UpdateAsync(recipe);

            return await MapToRecipeDtoWithDetailsAsync(recipe);
        }

        [Authorize(Policy = RecipePermissions.Recipes.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            var recipe = await _recipeRepository.GetAsync(id);

            await _recipeRepository.DeleteAsync(recipe);

            // Reçete silindiğinde ürünün son hesaplanan maliyeti artık geçersiz (bayat) kalmasın.
            await _productManager.ClearProductCostAsync(recipe.ProductId);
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

            // ✅ Cross-module: Ingredient'leri çek
            var ingredientIds = _recipeManager.GetRequiredIngredients(recipe).Keys.ToList();
            var ingredients = await _ingredientRepository.GetListAsync(i => ingredientIds.Contains(i.Id));

            // ✅ Ingredient cost map oluştur
            var ingredientCosts = await BuildIngredientCostMapAsync(recipe, ingredients);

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
        /// ✅ Cross-module orchestration: Recipe -> Ingredient cost map
        /// </summary>
        private async Task<Dictionary<Guid, IngredientCostInfo>> BuildIngredientCostMapAsync(
            Recipe recipe,
            List<Ingredient> ingredients)
        {
            var costMap = new Dictionary<Guid, IngredientCostInfo>();

            foreach (var item in recipe.Items)
            {
                var ingredient = ingredients.First(i => i.Id == item.IngredientId);

                // Birim dönüşüm faktörünü hesapla
                var conversionFactor = ingredient.ConvertToBaseUnit(1, item.UnitCode);

                costMap[item.IngredientId] = new IngredientCostInfo
                {
                    IngredientId = ingredient.Id,
                    IngredientName = ingredient.Name,
                    BaseUnitCode = ingredient.BaseUnit.Code,
                    UnitCost = ingredient.UnitCost,
                    ConversionFactor = conversionFactor,
                    Currency = ingredient.Currency,
                    WastePercentage = ingredient.WasteRate
                };
            }

            return costMap;
        }

        /// <summary>
        /// ✅ Cross-module mapping: Recipe entity -> RecipeDto (with Ingredient & Product data)
        /// </summary>
        private async Task<RecipeDto> MapToRecipeDtoWithDetailsAsync(Recipe recipe)
        {
            // ✅ Cross-module: Product bilgisini çek
            var product = await _productRepository.GetAsync(recipe.ProductId);

            // Reçetede bulunan alt reçete bilgilerini çek
            var subrecipes = JsonSerializer.Deserialize<List<Guid>>(recipe.Subrecipes) ?? new List<Guid>();
            var subrecipeItems = await _recipeRepository.GetListAsync(r => subrecipes.Contains(r.Id));

            // ✅ Cross-module: Ingredient bilgilerini çek
            var ingredientIds = recipe.Items.Select(i => i.IngredientId).ToList();
            var ingredients = await _ingredientRepository
                .GetListAsync(i => ingredientIds.Contains(i.Id));

            var ingredientDict = ingredients.ToDictionary(i => i.Id);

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
                CostPerPortion = product.Cost, // Cross-module data
                Currency = product.Currency,
                CreationTime = recipe.CreationTime,
                Items = recipe.Items.Select(item => new RecipeItemDto
                {
                    Id = item.Id,
                    IngredientId = item.IngredientId,
                    IngredientName = ingredientDict[item.IngredientId].Name, // Cross-module
                    IngredientCode = ingredientDict[item.IngredientId].Code, // Cross-module
                    Quantity = item.Quantity,
                    UnitCode = item.UnitCode,
                    DisplayOrder = item.DisplayOrder,
                    Notes = item.Notes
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
