using AutoMapper;
using Restaurant.Inventory.DTOs;
using Restaurant.Inventory.Entities;

namespace Restaurant.Inventory.Profiles
{
    public class InventoryApplicationAutoMapperProfile : Profile
    {
        public InventoryApplicationAutoMapperProfile()
        {
            /* ========================================
             * INGREDIENT MAPPINGS
             * ======================================== */

            // Ingredient -> IngredientDto
            CreateMap<Ingredient, IngredientDto>()
                .ForMember(dest => dest.BaseUnitCode, opt => opt.MapFrom(src => src.BaseUnit.Code))
                .ForMember(dest => dest.BaseUnitName, opt => opt.MapFrom(src => src.BaseUnit.Name))
                .ForMember(dest => dest.BaseUnitType, opt => opt.MapFrom(src => (int)src.BaseUnit.Type))
                .ForMember(dest => dest.TotalValue, opt => opt.MapFrom(src => src.CalculateTotalValue()))
                .ForMember(dest => dest.IsBelowReorderPoint, opt => opt.MapFrom(src => src.IsBelowReorderPoint()))
                .ForMember(dest => dest.UnitConversions, opt => opt.MapFrom(src => src.UnitConversions));

            // CreateIngredientDto -> Ingredient (constructor kullanılacak, sadece referans)
            // UpdateIngredientDto -> Ingredient (setter metodları kullanılacak)

            // Ingredient -> IngredientLookupDto (dropdown/lookup için basit DTO)
            CreateMap<Ingredient, IngredientLookupDto>()
                .ForMember(dest => dest.BaseUnitCode, opt => opt.MapFrom(src => src.BaseUnit.Code));

            /* ========================================
             * UNIT CONVERSION MAPPINGS
             * ======================================== */

            // IngredientUnitConversion -> IngredientUnitConversionDto
            CreateMap<IngredientUnitConversion, IngredientUnitConversionDto>()
                .ForMember(dest => dest.UnitCode, opt => opt.MapFrom(src => src.AlternativeUnit.Code))
                .ForMember(dest => dest.UnitName, opt => opt.MapFrom(src => src.AlternativeUnit.Name))
                .ForMember(dest => dest.UnitType, opt => opt.MapFrom(src => src.AlternativeUnit.Type));

            /* ========================================
             * STOCK TRANSACTION MAPPINGS
             * ======================================== */

            // StockTransaction -> StockTransactionDto
            CreateMap<StockTransaction, StockTransactionDto>()
                .ForMember(dest => dest.IngredientName, opt => opt.Ignore()); // Manuel set edilecek

            // CreateStockTransactionDto -> StockTransaction (constructor kullanılacak)
        }
    }
}
