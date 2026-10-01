using Microsoft.EntityFrameworkCore;
using System;
using Volo.Abp;

namespace Restaurant.Products.Entities
{
    /// <summary>
    /// Bir seçeneğin reçetedeki malzeme tüketimine etkisini temsil eder. Pozitif değerler malzeme eklerken, negatif değerler malzeme azaltır veya çıkarır.
    ///
    /// <para>
    /// bkz. REST-319 - <c>ModifierOption.OwnsMany</c> ile taşınan owned tip. <c>[Owned]</c> şart:
    /// EF'in convention keşfi tipi bir context'te "owned değil" sayabiliyor ve <c>OwnsMany</c> o
    /// context'i kurarken patlıyor (bkz. CLAUDE.md). Öznitelik ayrıca "bu tip köküyle taşınır"
    /// bilgisini koddan okunur kılıyor.
    /// </para>
    /// </summary>
    [Owned]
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
