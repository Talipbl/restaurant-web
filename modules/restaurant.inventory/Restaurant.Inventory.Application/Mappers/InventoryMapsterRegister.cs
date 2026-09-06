using Mapster;
using Restaurant.Inventory.Dtos.IngredientDtos;
using Restaurant.Inventory.Dtos.PurchaseOrderDtos;
using Restaurant.Inventory.Dtos.StockCountDtos;
using Restaurant.Inventory.Dtos.StockTransferDtos;
using Restaurant.Inventory.Dtos.SupplierDtos;
using Restaurant.Inventory.Dtos.SupplierIngredientDtos;
using Restaurant.Inventory.Entities;

namespace Restaurant.Inventory.Mappers
{
    public class InventoryMapsterRegister : IRegister
    {
        public void Register(TypeAdapterConfig config)
        {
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

            config.NewConfig<Supplier, SupplierDetailDto>()
                .Map(dest => dest.IngredientCount, src => src.Ingredients == null ? 0 : src.Ingredients.Count);

            config.NewConfig<PurchaseOrder, PurchaseOrderDto>()
                .Map(dest => dest.Status, src => (int)src.Status);

            config.NewConfig<StockCount, StockCountDto>()
                .Map(dest => dest.Status, src => (int)src.Status);

            config.NewConfig<StockTransfer, StockTransferDto>()
                .Map(dest => dest.Status, src => (int)src.Status);
        }
    }
}
