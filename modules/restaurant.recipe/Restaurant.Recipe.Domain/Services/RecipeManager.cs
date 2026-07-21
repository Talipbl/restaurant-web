using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Restaurant.Recipes;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Restaurant.Recipes.Services
{
    public class RecipeManager : DomainService, ITransientDependency
    {
        public RecipeManager()
        {
            
        }

        /// <summary>
        /// Verilen ingredient maliyet bilgileri ile reçete maliyetini hesapla
        /// </summary>
        public RecipeCostResult CalculateRecipeCost(
            Recipe recipe,
            Dictionary<Guid, IngredientCostInfo> ingredientCosts)
        {
            if (!recipe.HasItems())
            {
                return new RecipeCostResult
                {
                    TotalCost = 0,
                    CostPerPortion = 0,
                    ItemCosts = new List<RecipeItemCost>(),
                    Currency = "TRY"
                };
            }

            var itemCosts = new List<RecipeItemCost>();
            decimal totalCost = 0;
            string? currency = null;

            foreach (var item in recipe.Items)
            {
                if (!ingredientCosts.TryGetValue(item.IngredientId, out var costInfo))
                {
                    throw new BusinessException(RecipeErrorCodes.IngredientCostNotProvided)
                        .WithData("IngredientId", item.IngredientId);
                }

                // Para birimi kontrolü
                currency ??= costInfo.Currency;
                if (costInfo.Currency != currency)
                {
                    throw new BusinessException(RecipeErrorCodes.MixedCurrency);
                }

                // Maliyet hesaplama
                var quantityInBase = item.Quantity * costInfo.ConversionFactor;
                var baseCost = quantityInBase * costInfo.UnitCost;

                // Fire oranını uygula: EP_Cost = AP_Cost / (1 - waste/100)
                var yieldFactor = 1 - (costInfo.WastePercentage / 100m);
                if (yieldFactor <= 0)
                {
                    throw new BusinessException(RecipeErrorCodes.InvalidWastePercentage)
                        .WithData("IngredientName", costInfo.IngredientName);
                }

                var itemCost = baseCost / yieldFactor;

                totalCost += itemCost;

                itemCosts.Add(new RecipeItemCost
                {
                    IngredientId = item.IngredientId,
                    IngredientName = costInfo.IngredientName,
                    Quantity = item.Quantity,
                    UnitCode = item.UnitCode,
                    QuantityInBaseUnit = quantityInBase,
                    BaseUnitCode = costInfo.BaseUnitCode,
                    UnitCost = costInfo.UnitCost,
                    TotalCost = itemCost,
                    WastePercentage = costInfo.WastePercentage
                });
            }

            return new RecipeCostResult
            {
                TotalCost = totalCost,
                CostPerPortion = totalCost / recipe.PortionSize,
                ItemCosts = itemCosts,
                Currency = currency ?? "TRY"
            };
        }

        /// <summary>
        /// Reçete için gerekli ingredient ID'lerini ve unit code'larını getir
        /// </summary>
        public Dictionary<Guid, string> GetRequiredIngredients(Recipe recipe)
        {
            return recipe.Items.ToDictionary(
                i => i.IngredientId,
                i => i.UnitCode
            );
        }

        /// <summary>
        /// Reçete yapısını validate et (domain kuralları)
        /// </summary>
        public void ValidateRecipeStructure(Recipe recipe)
        {
            if (!recipe.HasItems())
            {
                throw new BusinessException(RecipeErrorCodes.NoItems);
            }

            if (recipe.PortionSize <= 0)
            {
                throw new BusinessException(RecipeErrorCodes.InvalidPortionSize);
            }

            // Duplicate ingredient kontrolü
            var duplicates = recipe.Items
                .GroupBy(i => i.IngredientId)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            if (duplicates.Any())
            {
                throw new BusinessException(RecipeErrorCodes.DuplicateIngredients)
                    .WithData("Ingredients", string.Join(", ", duplicates));
            }

            var subrecipeIds = string.IsNullOrWhiteSpace(recipe.Subrecipes)
                ? new List<Guid>()
                : JsonSerializer.Deserialize<List<Guid>>(recipe.Subrecipes) ?? new List<Guid>();

            var dublicateSubrecipes = subrecipeIds
                .GroupBy(id => id)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            if (dublicateSubrecipes.Any())
            {
                throw new BusinessException(RecipeErrorCodes.DuplicateSubrecipes)
                    .WithData("Subrecipes", string.Join(", ", dublicateSubrecipes));
            }
        }

        /// <summary>
        /// Belirli porsiyon sayısı için gerekli ingredient miktarlarını hesapla
        /// </summary>
        public Dictionary<Guid, decimal> CalculateRequiredQuantities(
            Recipe recipe,
            decimal numberOfPortions)
        {
            var multiplier = numberOfPortions / recipe.PortionSize;

            return recipe.Items.ToDictionary(
                i => i.IngredientId,
                i => i.Quantity * multiplier
            );
        }
    }
}
