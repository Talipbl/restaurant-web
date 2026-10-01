using System.Collections.Generic;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// Aynı UnitType (Weight, Volume) içindeki standart metrik birimler arasındaki dönüşüm
    /// fiziksel bir sabittir (1 kg = 1000 g gibi) ve ingredient'e göre değişmez; bu yüzden
    /// elle girilmesine gerek yoktur. Count (pcs) gibi ingredient'e özgü birimler (yoğunluk,
    /// adet ağırlığı vb.) bu tablonun dışındadır ve manuel ConversionFactor gerektirir.
    /// </summary>
    internal static class StandardMetricUnits
    {
        // Değer: birimin, kendi UnitType'ı içindeki referans birime (gram / mililitre) göre çarpanı
        private static readonly Dictionary<string, decimal> ReferenceMultipliers = new()
        {
            ["kg"] = 1000m,
            ["g"] = 1m,
            ["lt"] = 1000m,
            ["ml"] = 1m,
        };

        public static bool TryGetConversionFactor(UnitOfMeasure from, UnitOfMeasure to, out decimal factor)
        {
            factor = 0;

            if (from.Type != to.Type)
                return false;

            if (!ReferenceMultipliers.TryGetValue(from.Code, out var fromMultiplier) ||
                !ReferenceMultipliers.TryGetValue(to.Code, out var toMultiplier))
                return false;

            factor = fromMultiplier / toMultiplier;
            return true;
        }
    }
}
