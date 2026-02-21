using System;
using System.Collections.Generic;
using Volo.Abp.Domain.Values;

namespace Restaurant.Inventory.Entities
{
    public class IngredientUnitConversion
    {
        public int Id { get; private set; }
        public UnitOfMeasure AlternativeUnit { get; private set; }

        /// <summary>
        /// 1 AlternativeUnit = ConversionFactor * BaseUnit
        /// Örnek: 1 kg = 1000 gr => ConversionFactor = 1000
        /// </summary>
        public decimal ConversionFactor { get; private set; }

        /// <summary>
        /// Bu birim alışlarda kullanılabilir mi?
        /// </summary>
        public bool IsForPurchase { get; private set; }

        /// <summary>
        /// Bu birim reçetelerde kullanılabilir mi?
        /// </summary>
        public bool IsForRecipe { get; private set; }

        private IngredientUnitConversion() { }

        public IngredientUnitConversion(
            UnitOfMeasure alternativeUnit,
            decimal conversionFactor,
            bool isForPurchase = true,
            bool isForRecipe = true)
        {
            if (conversionFactor <= 0)
                throw new ArgumentException("Conversion factor must be positive", nameof(conversionFactor));

            AlternativeUnit = alternativeUnit;
            ConversionFactor = conversionFactor;
            IsForPurchase = isForPurchase;
            IsForRecipe = isForRecipe;
        }
    }
}
