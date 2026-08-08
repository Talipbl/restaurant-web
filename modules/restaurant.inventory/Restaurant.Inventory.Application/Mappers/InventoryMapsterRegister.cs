using Mapster;
using Restaurant.Inventory.Dtos;
using Restaurant.Inventory.Dtos.PurchaseOrderDtos;
using Restaurant.Inventory.Dtos.StockCountDtos;
using Restaurant.Inventory.Dtos.StockTransferDtos;
using Restaurant.Inventory.Dtos.SupplierDtos;
using Restaurant.Inventory.Dtos.SupplierIngredientDtos;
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

            // SupplierDetailDto : SupplierDto ama Mapster, üst tip için yapılan eşlemeyi alt tipe
            // otomatik uygulamaz - IngredientCount burada da ayrıca tanımlanmalı. Ingredients
            // (fiyat listesi) alanı SupplierAppService.GetDetailAsync'te elle dolduruluyor.
            config.NewConfig<Supplier, SupplierDetailDto>()
                .Map(dest => dest.IngredientCount, src => src.Ingredients == null ? 0 : src.Ingredients.Count);

            // PurchaseOrderDto.Lines, PurchaseOrderAppService.MapToDto'da IngredientDefinition
            // bilgisiyle birleştirilerek elle dolduruluyor (bkz. SupplierIngredientAppService ile
            // aynı desen) - burada yalnızca enum -> int dönüşümü tanımlanır.
            config.NewConfig<PurchaseOrder, PurchaseOrderDto>()
                .Map(dest => dest.Status, src => (int)src.Status);

            // StockCountDto.Lines, StockCountAppService.BuildDtoAsync'te IngredientDefinition
            // bilgisi ve SnapshotTime sonrası aktivite bayrağıyla birleştirilerek elle dolduruluyor
            // - burada yalnızca enum -> int dönüşümü tanımlanır.
            config.NewConfig<StockCount, StockCountDto>()
                .Map(dest => dest.Status, src => (int)src.Status);

            // StockTransferDto.Lines ve *OrganizationUnitName, StockTransferAppService.BuildDtoAsync'te
            // IngredientDefinition/OrganizationUnit bilgisiyle birleştirilerek elle dolduruluyor -
            // burada yalnızca enum -> int dönüşümü tanımlanır. StockTransferLine -> StockTransferLineDto
            // için ayrı bir config YOK: TransferLossQuantity/TransferLossAmount dahil tüm alanlar aynı
            // isimle bire bir eşleşiyor (bkz. StockCountLine.DifferenceQuantity/DifferenceAmount ile
            // aynı desen).
            config.NewConfig<StockTransfer, StockTransferDto>()
                .Map(dest => dest.Status, src => (int)src.Status);
        }
    }
}
