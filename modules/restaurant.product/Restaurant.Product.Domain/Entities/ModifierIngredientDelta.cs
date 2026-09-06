using System;
using Volo.Abp;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Bir seçeneğin reçetedeki malzeme tüketimine etkisini temsil eder. Pozitif değerler malzeme eklerken, negatif değerler malzeme azaltır veya çıkarır.
    /// </summary>
    public class ModifierIngredientDelta
    {
        public Guid IngredientDefinitionId { get; private set; }

        public decimal DeltaQuantity { get; private set; }

        public string UnitCode { get; private set; }

        private ModifierIngredientDelta() { }

        public ModifierIngredientDelta(Guid ingredientDefinitionId, decimal deltaQuantity, string unitCode)
        {
            IngredientDefinitionId = ingredientDefinitionId;
            DeltaQuantity = deltaQuantity;
            SetUnitCode(unitCode);
        }

        public void SetUnitCode(string unitCode)
        {
            UnitCode = Check.NotNullOrWhiteSpace(unitCode, nameof(unitCode), 10);
        }
    }
}
