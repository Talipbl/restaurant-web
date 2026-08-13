using System;
using System.Collections.Generic;
using System.Linq;
using Restaurant.Recipes;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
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
                if (!ingredientCosts.TryGetValue(item.IngredientDefinitionId, out var costInfo))
                {
                    throw new BusinessException(RecipeErrorCodes.IngredientCostNotProvided)
                        .WithData("IngredientId", item.IngredientDefinitionId);
                }

                // Para birimi kontrolü
                currency ??= costInfo.Currency;
                if (costInfo.Currency != currency)
                {
                    throw new BusinessException(RecipeErrorCodes.MixedCurrency);
                }

                var itemCost = CalculateItemCost(item.IngredientDefinitionId, item.Quantity, item.UnitCode, costInfo);

                totalCost += itemCost.TotalCost;
                itemCosts.Add(itemCost);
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
        /// Tek bir malzeme kalemi için maliyet hesabı - CalculateRecipeCost'un Items döngüsünden
        /// AYRIŞTIRILDI (bkz. REST-174) çünkü stoklanan alt reçeteler (referans verilen reçetenin
        /// OutputIngredientDefinitionId'si dolu - bkz. REST-202) maliyet açısından normal bir
        /// RecipeItem ile YAPISAL OLARAK AYNIDIR (bir IngredientDefinition + miktar + birim) -
        /// RecipeAppService bu metodu hem Items hem stoklanan alt reçete satırları için tekrar kullanır.
        /// </summary>
        public RecipeItemCost CalculateItemCost(Guid ingredientDefinitionId, decimal quantity, string unitCode, IngredientCostInfo costInfo)
        {
            var quantityInBase = quantity * costInfo.ConversionFactor;
            var baseCost = quantityInBase * costInfo.UnitCost;

            // Fire oranını uygula: EP_Cost = AP_Cost / (1 - waste/100)
            var yieldFactor = 1 - (costInfo.WastePercentage / 100m);
            if (yieldFactor <= 0)
            {
                throw new BusinessException(RecipeErrorCodes.InvalidWastePercentage)
                    .WithData("IngredientName", costInfo.IngredientName);
            }

            var totalCost = baseCost / yieldFactor;

            return new RecipeItemCost
            {
                IngredientDefinitionId = ingredientDefinitionId,
                IngredientName = costInfo.IngredientName,
                Quantity = quantity,
                UnitCode = unitCode,
                QuantityInBaseUnit = quantityInBase,
                BaseUnitCode = costInfo.BaseUnitCode,
                UnitCost = costInfo.UnitCost,
                TotalCost = totalCost,
                WastePercentage = costInfo.WastePercentage
            };
        }

        /// <summary>
        /// Phantom bir alt reçetenin üst reçeteye maliyet katkısı: CostPerPortion zaten "alt
        /// reçetenin PortionUnit'inin TEK biriminin maliyeti"dir (TotalCost / PortionSize - bkz.
        /// CalculateRecipeCost); quantityUsed de AYNI PortionUnit cinsindendir (bkz.
        /// RecipeSubRecipe.Quantity XML doc) - bu yüzden doğrudan çarpılır, TEKRAR PortionSize'a
        /// bölünmez (bölünürse çift bölme olur, PortionSize kadar yanlış küçük çıkar).
        /// Fire kuralı burada BİLEREK uygulanmıyor - alt reçete kullanımında fire nasıl işleyeceği
        /// ayrı bir issue'nun kararına bırakıldı (bkz. ticket açıklaması).
        /// </summary>
        public decimal CalculateSubRecipeContribution(decimal quantityUsed, decimal subRecipeCostPerPortion)
        {
            return quantityUsed * subRecipeCostPerPortion;
        }

        /// <summary>
        /// Reçete için gerekli ingredient ID'lerini ve unit code'larını getir
        /// </summary>
        public Dictionary<Guid, string> GetRequiredIngredients(Recipe recipe)
        {
            return recipe.Items.ToDictionary(
                i => i.IngredientDefinitionId,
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
                .GroupBy(i => i.IngredientDefinitionId)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            if (duplicates.Any())
            {
                throw new BusinessException(RecipeErrorCodes.DuplicateIngredients)
                    .WithData("Ingredients", string.Join(", ", duplicates));
            }

            // Ana savunma hattı Recipe.AddSubRecipe'de (anında reddeder) - burası, doğrudan entity
            // manipülasyonuna karşı ikinci bir savunma katmanı (bkz. Items'ın duplicate kontrolüyle
            // aynı desen, yukarısı).
            var duplicateSubrecipes = recipe.SubRecipes
                .GroupBy(sr => sr.SubRecipeId)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            if (duplicateSubrecipes.Any())
            {
                throw new BusinessException(RecipeErrorCodes.DuplicateSubrecipes)
                    .WithData("Subrecipes", string.Join(", ", duplicateSubrecipes));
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
                i => i.IngredientDefinitionId,
                i => i.Quantity * multiplier
            );
        }
    }
}
