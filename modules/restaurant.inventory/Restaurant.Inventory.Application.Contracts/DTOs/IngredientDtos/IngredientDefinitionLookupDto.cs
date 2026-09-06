using System;
using System.Collections.Generic;

namespace Restaurant.Inventory.Dtos.IngredientDtos
{
    /// <summary>
    /// Tenant geneli ingredient tanımı için lookup - şube stok/aktiflik durumundan bağımsız,
    /// her zaman tüm tanımları döner (bkz. IIngredientAppService.GetDefinitionLookupAsync).
    /// </summary>
    public class IngredientDefinitionLookupDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public string Code { get; set; }
        public string BaseUnitCode { get; set; }

        /// <summary>
        /// Alış için kullanılabilir birim kodları (bkz. IngredientDefinition.GetPurchaseUnits).
        /// Tedarikçi fiyatı girilirken PurchaseUnitCode bu listeden seçilmelidir.
        /// </summary>
        public List<string> PurchaseUnitCodes { get; set; } = new();

        /// <summary>Reçetelerde kullanılabilir birim kodları.</summary>
        public List<string> RecipeUnitCodes { get; set; } = new();
    }
}
