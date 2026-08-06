using System;
using Restaurant.Inventory.Entities;

namespace Restaurant.Inventory.Services
{
    /// <summary>
    /// Otomatik sipariş önerisi (bkz. REST-145/162) için saf hesaplama - durum tutmaz,
    /// repository/DI kullanmaz, bu yüzden DomainService değil static bir yardımcı sınıftır.
    /// </summary>
    public static class OrderSuggestionCalculator
    {
        /// <summary>
        /// Önerilen miktarı BASE UNIT cinsinden hesaplar (bkz. REST-162).
        ///
        /// TargetStockLevel tanımlıysa mevcut Ingredient.CalculateSuggestedOrderQuantity() ile
        /// TUTARLI kalınır (iki farklı mantık üretilmez) - kullanıcının elle girdiği hedef stok
        /// seviyesi, algoritmanın tüketim hızı tahmininden ÖNCELİKLİDİR. TargetStockLevel tanımsız
        /// olduğunda ise CalculateSuggestedOrderQuantity()'nin basit ReorderPoint-CurrentStock
        /// fallback'i yerine, tedarik süresi boyunca beklenen talebi de hesaba katan bu formül
        /// kullanılır: tüketim × (tedarik süresi + emniyet günü) + ReorderPoint - CurrentStock.
        ///
        /// Sonuç &lt;= 0 ise 0 döner (öneri üretilmez - bkz. REST-162 kabul kriteri).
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
        /// BASE UNIT miktarını alış birimine çevirir, yukarı yuvarlar (bkz. REST-162: "0,29 çuval
        /// → 1 çuval") ve minimum sipariş miktarının altındaysa ona yükseltir. Yuvarlama sonrası
        /// base unit karşılığını da döner ki kullanıcı ne kadar fazla aldığını görebilsin.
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
