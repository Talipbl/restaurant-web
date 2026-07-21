using System;

namespace Restaurant.Inventory.DTOs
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
    }
}
