using System;
using System.Collections.Generic;

namespace Restaurant.Recipes.BackgroundJobs
{
    /// <summary>
    /// bkz. REST-178 - bir işlemde (mal kabul, transfer, üretim, manuel düzenleme) maliyeti
    /// GERÇEKTEN değişen tüm IngredientDefinition id'leri TEK bir job'ta toplanır (Jira: "mal
    /// kabul işlemi etkilenen IngredientDefinition id'lerini kuyruğa bırakır, job reçete → şube
    /// kırılımında toplu hesaplar" - tek irsaliyede 30 malzeme = 30 ayrı job DEĞİL, TEK job).
    /// </summary>
    [Serializable]
    public class RecalculateRecipeCostsJobArgs
    {
        public List<Guid> IngredientDefinitionIds { get; set; } = new();
    }
}
