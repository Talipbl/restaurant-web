using System;
using Restaurant.Inventory.Entities;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Otomatik sipariş önerisi hesaplamaları için yardımcı servis.
    /// </summary>
    public static class OrderSuggestionCalculator
    {
        /// <summary>
        /// Günlük tüketim oranı, efektif lead time ve safety stock gün sayısına göre sipariş önerisi miktarını hesaplar.
        /// </summary>
        public static decimal CalculateBaseSuggestedQuantity(
            Ingredient ingredient,
            decimal dailyConsumptionRate,
            int effectiveLeadTimeDays,
            int safetyStockDays)
        {
            if (ingredient.TargetStockLevel.HasValue)
            {
                return ingredient.CalculateSuggestedOrderQuantity();
            }

            var demandDuringLeadTime = dailyConsumptionRate * (effectiveLeadTimeDays + safetyStockDays);
            var suggested = demandDuringLeadTime + ingredient.ReorderPoint - ingredient.CurrentStock;

            return suggested > 0 ? suggested : 0;
        }

        /// <summary>
        /// Verilen baseQuantity miktarını, tanımda belirtilen purchaseUnitCode birimine yuvarlar ve minimum sipariş miktarını uygular.
        /// </summary>
        public static (decimal PurchaseQuantity, decimal BaseUnitEquivalent) RoundToPurchaseUnit(
            IngredientDefinition definition,
            decimal baseQuantity,
            string purchaseUnitCode,
            decimal? minimumOrderQuantity)
        {
            var rawInPurchaseUnit = definition.ConvertFromBaseUnit(baseQuantity, purchaseUnitCode);
            var roundedUp = Math.Ceiling(rawInPurchaseUnit);

            if (minimumOrderQuantity.HasValue && roundedUp < minimumOrderQuantity.Value)
            {
                roundedUp = minimumOrderQuantity.Value;
            }

            var baseEquivalent = definition.ConvertToBaseUnit(roundedUp, purchaseUnitCode);

            return (roundedUp, baseEquivalent);
        }
    }
}
