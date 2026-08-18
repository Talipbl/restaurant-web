using System;
using Volo.Abp;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// bkz. REST-183 - bir ModifierOption'ın reçeteye etkisi: DeltaQuantity POZİTİFSE malzeme
    /// EKLENİR, NEGATİFSE azaltılır/çıkarılır. Azaltma, reçetedeki miktarla CLAMP'lenir (bkz.
    /// ProductConsumptionResolver.ApplyModifierIngredientDeltasAsync - max(0, mevcut+delta)) -
    /// burada ayrı bir doğrulama YOK çünkü clamp, reçete miktarı bilinmeden burada uygulanamaz.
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
