using AutoMapper;
using Restaurant.Product.DTOs;
using Restaurant.Product.Entities;

namespace Restaurant.Product.Profiles
{
    public class ProductApplicationAutoMapperProfile : Profile
    {
        public ProductApplicationAutoMapperProfile()
        {
            /* ========================================
             * PRODUCT MAPPINGS
             * ======================================== */

            // Product -> ProductDto
            CreateMap<Entities.Product, ProductDto>()
                .ForMember(dest => dest.CategoryName, opt => opt.Ignore()) // Manuel set edilecek
                .ForMember(dest => dest.ProfitMargin, opt => opt.MapFrom(src => src.ProfitMarginPercentage))
                .ForMember(dest => dest.ProfitAmount, opt => opt.MapFrom(src => src.CalculateProfitAmount()));

            // CreateProductDto -> Product (constructor kullanılacak)
            // UpdateProductDto -> Product (setter metodları kullanılacak)

            // Product -> ProductLookupDto (dropdown için)
            CreateMap<Entities.Product, ProductLookupDto>();

            /* ========================================
             * PRODUCT CATEGORY MAPPINGS
             * ======================================== */

            // ProductCategory -> ProductCategoryDto
            CreateMap<ProductCategory, ProductCategoryDto>()
                .ForMember(dest => dest.ParentCategoryName, opt => opt.Ignore()); // Manuel set edilecek

            // CreateProductCategoryDto -> ProductCategory (constructor)
            // UpdateProductCategoryDto -> ProductCategory (setters)    

            // ProductCategory -> ProductCategoryLookupDto
            CreateMap<ProductCategory, ProductCategoryLookupDto>();
        }
    }
}
