using Mapster;
using Restaurant.Inventory.Dtos;
using Restaurant.Inventory.Dtos.SupplierDtos;
using Restaurant.Inventory.Entities;

namespace Restaurant.Inventory.Mappers
{
    /// <summary>
    /// Mapster adı birebir eşleşen alanları kendiliğinden eşlediği ve kaynağı olmayan hedef
    /// alanları sessizce atladığı için burada YALNIZCA hesaplanmış veya farklı isimli alanlar
    /// tanımlanır. Supplier -> SupplierLookupDto gibi tamamen bire bir eşlemeler için hiçbir
    /// tanım yoktur (ve gerekmez).
    ///
    /// Bu sınıf modül assembly'si taranarak otomatik uygulanır
    /// (bkz. AddMapsterObjectMapper - InventoryApplicationModule).
    /// </summary>
    public class InventoryMapsterRegister : IRegister
    {
        public void Register(TypeAdapterConfig config)
        {
            // IngredientDto'nun Name/Code/Description/BaseUnit*/UnitConversions alanları artık
            // IngredientDefinition'da tutuluyor; bunlar AppService'te tanım entity'siyle
            // birleştirilerek dolduruluyor (bkz. IngredientAppService.MapToIngredientDto).
            config.NewConfig<Ingredient, IngredientDto>()
                .Map(dest => dest.TotalValue, src => src.CalculateTotalValue())
                .Map(dest => dest.IsBelowReorderPoint, src => src.IsBelowReorderPoint())
                .Map(dest => dest.WastePercentage, src => src.WasteRate);

            config.NewConfig<IngredientUnitConversion, IngredientUnitConversionDto>()
                .Map(dest => dest.UnitCode, src => src.AlternativeUnit.Code)
                .Map(dest => dest.UnitName, src => src.AlternativeUnit.Name)
                .Map(dest => dest.UnitType, src => (int)src.AlternativeUnit.Type);

            config.NewConfig<Supplier, SupplierDto>()
                .Map(dest => dest.IngredientCount, src => src.Ingredients == null ? 0 : src.Ingredients.Count);
        }
    }
}
