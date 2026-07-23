using AutoMapper;
using Restaurant.Inventory.DTOs;
using Restaurant.Inventory.DTOs.SupplierDtos;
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

            // Ingredient (stok) -> IngredientDto
            // Name/Code/BaseUnit/UnitConversions artık IngredientDefinition'da; bu alanlar
            // AppService'te tanım entity'siyle birleştirilerek manuel dolduruluyor (bkz.
            // IngredientAppService.MapToIngredientDto).
            CreateMap<Ingredient, IngredientDto>()
                .ForMember(dest => dest.Name, opt => opt.Ignore())
                .ForMember(dest => dest.Code, opt => opt.Ignore())
                .ForMember(dest => dest.Description, opt => opt.Ignore())
                .ForMember(dest => dest.BaseUnitCode, opt => opt.Ignore())
                .ForMember(dest => dest.BaseUnitName, opt => opt.Ignore())
                .ForMember(dest => dest.BaseUnitType, opt => opt.Ignore())
                .ForMember(dest => dest.UnitConversions, opt => opt.Ignore())
                .ForMember(dest => dest.TotalValue, opt => opt.MapFrom(src => src.CalculateTotalValue()))
                .ForMember(dest => dest.IsBelowReorderPoint, opt => opt.MapFrom(src => src.IsBelowReorderPoint()))
                .ForMember(dest => dest.WastePercentage, opt => opt.MapFrom(src => src.WasteRate));

            // CreateIngredientDto -> Ingredient (constructor kullanılacak, sadece referans)
            // UpdateIngredientDto -> Ingredient (setter metodları kullanılacak)

            // Ingredient -> IngredientLookupDto (dropdown/lookup için basit DTO)
            // Name/Code/BaseUnitCode tanımdan geldiği için AppService'te manuel dolduruluyor.
            CreateMap<Ingredient, IngredientLookupDto>()
                .ForMember(dest => dest.Name, opt => opt.Ignore())
                .ForMember(dest => dest.Code, opt => opt.Ignore())
                .ForMember(dest => dest.BaseUnitCode, opt => opt.Ignore());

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

            /* ========================================
            * SUPPLIER MAPPINGS
            * ======================================== */

            // Supplier -> SupplierDto
            CreateMap<Supplier, SupplierDto>()
                .ForMember(dest => dest.IngredientCount,
                    opt => opt.MapFrom(src => src.Ingredients != null
                        ? src.Ingredients.Count
                        : 0))
                .ForMember(dest => dest.CreationTime,
                    opt => opt.MapFrom(src => src.CreationTime));


            // Supplier -> SupplierLookupDto
            CreateMap<Supplier, SupplierLookupDto>()
                .ForMember(dest => dest.Id, opt => opt.MapFrom(src => src.Id))
                .ForMember(dest => dest.Title, opt => opt.MapFrom(src => src.Title))
                .ForMember(dest => dest.Code, opt => opt.MapFrom(src => src.Code))
                .ForMember(dest => dest.IdentityNumber, opt => opt.MapFrom(src => src.IdentityNumber));


            // Supplier -> SupplierDetailDto
            CreateMap<Supplier, SupplierDetailDto>()
                .ForMember(dest => dest.IngredientCount,
                    opt => opt.MapFrom(src => src.Ingredients != null ? src.Ingredients.Count : 0))
                .ForMember(dest => dest.Ingredients,
                    opt => opt.MapFrom(src => src.Ingredients));

            // SupplierIngredient -> SupplierIngredientDto
            // IngredientName/IngredientCode/BaseUnitCode artık IngredientDefinition'da;
            // bu alanları dolduran kod tanım entity'siyle birleştirmelidir (şu an hiçbir
            // AppService bu mapping'i kullanmıyor).
            CreateMap<Ingredient, SupplierIngredientDto>()
                .ForMember(dest => dest.IngredientId,
                    opt => opt.MapFrom(src => src.Id))
                .ForMember(dest => dest.IngredientName, opt => opt.Ignore())
                .ForMember(dest => dest.IngredientCode, opt => opt.Ignore())
                .ForMember(dest => dest.BaseUnitCode, opt => opt.Ignore())
                .ForMember(dest => dest.CurrentStock,
                    opt => opt.MapFrom(src => src.CurrentStock))
                .ForMember(dest => dest.UnitCost,
                    opt => opt.MapFrom(src => src.UnitCost));

            //// CreateSupplierDto -> Supplier
            //CreateMap<CreateSupplierDto, Supplier>()
            //    .ForMember(dest => dest.Id, opt => opt.Ignore())
            //    .ForMember(dest => dest.IsActive, opt => opt.Ignore())
            //    .ForMember(dest => dest.Ingredients, opt => opt.Ignore());

            //// UpdateSupplierDto -> Supplier
            //CreateMap<UpdateSupplierDto, Supplier>()
            //    .ForMember(dest => dest.Id, opt => opt.Ignore())
            //    .ForMember(dest => dest.Ingredients, opt => opt.Ignore());
        }
    }
}
