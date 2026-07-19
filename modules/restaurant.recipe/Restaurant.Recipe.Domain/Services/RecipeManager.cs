using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;

namespace Restaurant.Recipes.Services
{
    /// <summary>
    /// Reçete yönetimi domain service
    /// Cross-module bağımlılık YOK - sadece Recipe aggregate ile çalışır
    /// </summary>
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
                    throw new BusinessException(
                        code: "Recipe:IngredientCostNotProvided",
                        message: $"Cost info not provided for ingredient {item.IngredientId}"
                    );
                }

                // Para birimi kontrolü
                currency ??= costInfo.Currency;
                if (costInfo.Currency != currency)
                {
                    throw new BusinessException(
                        code: "Recipe:MixedCurrency",
                        message: "All ingredients must have same currency"
                    );
                }

                // Maliyet hesaplama
                var quantityInBase = item.Quantity * costInfo.ConversionFactor;
                var baseCost = quantityInBase * costInfo.UnitCost;

                // Fire oranını uygula: EP_Cost = AP_Cost / (1 - waste/100)
                var yieldFactor = 1 - (costInfo.WastePercentage / 100m);
                if (yieldFactor <= 0)
                {
                    throw new BusinessException(
                        code: "Recipe:InvalidWastePercentage",
                        message: $"Waste percentage must be less than 100 for ingredient {costInfo.IngredientName}"
                    );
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
                throw new BusinessException(
                    code: "Recipe:NoItems",
                    message: "Recipe must have at least one item"
                );
            }

            if (recipe.PortionSize <= 0)
            {
                throw new BusinessException(
                    code: "Recipe:InvalidPortionSize",
                    message: "Portion size must be positive"
                );
            }

            // Duplicate ingredient kontrolü
            var duplicates = recipe.Items
                .GroupBy(i => i.IngredientId)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            if (duplicates.Any())
            {
                throw new BusinessException(
                    code: "Recipe:DuplicateIngredients",
                    message: $"Recipe contains duplicate ingredients: {string.Join(", ", duplicates)}"
                );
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
                throw new BusinessException(
                    code: "Recipe:DuplicateSubrecipes",
                    message: $"Recipe contains duplicate subrecipes: {string.Join(", ", dublicateSubrecipes)}"
                );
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

    /// <summary>
    /// Ingredient maliyet bilgisi (Application layer'dan gelecek)
    /// </summary>
    public class IngredientCostInfo
    {
        public Guid IngredientId { get; set; }
        public string IngredientName { get; set; }
        public string BaseUnitCode { get; set; }
        public decimal UnitCost { get; set; }

        /// <summary>
        /// Birim dönüşüm faktörü: 1 item.UnitCode = ConversionFactor * BaseUnit
        /// Örn: item.UnitCode="g", BaseUnit="kg" => ConversionFactor=0.001
        /// </summary>
        public decimal ConversionFactor { get; set; }

        public string Currency { get; set; }
        public decimal WastePercentage { get; set; }
    }

    /// <summary>
    /// Reçete maliyet hesaplama sonucu
    /// </summary>
    public class RecipeCostResult
    {
        public decimal TotalCost { get; set; }
        public decimal CostPerPortion { get; set; }
        public string Currency { get; set; }
        public List<RecipeItemCost> ItemCosts { get; set; }
    }

    public class RecipeItemCost
    {
        public Guid IngredientId { get; set; }
        public string IngredientName { get; set; }
        public decimal Quantity { get; set; }
        public string UnitCode { get; set; }
        public decimal QuantityInBaseUnit { get; set; }
        public string BaseUnitCode { get; set; }
        public decimal UnitCost { get; set; }
        public decimal TotalCost { get; set; }
        public decimal WastePercentage { get; set; }
    }
}
