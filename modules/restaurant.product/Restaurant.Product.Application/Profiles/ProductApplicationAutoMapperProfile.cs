using AutoMapper;
using Restaurant.Products.Dtos;
using Restaurant.Products.Entities;

namespace Restaurant.Products.Profiles
{
    public class ProductApplicationAutoMapperProfile : Profile
    {
        public ProductApplicationAutoMapperProfile()
        {
            /* ========================================
             * PRODUCT MAPPINGS
             * ======================================== */

            // Product -> ProductDto
            // Cost/ProfitMargin/ProfitAmount artık şubeye özel (ProductOrganizationUnit) - AppService
            // katmanında ilgili şube bağlamına göre manuel dolduruluyor (bkz. ProductsAppService,
            // ProductAvailabilityAppService).
            CreateMap<Product, ProductDto>()
                .ForMember(dest => dest.CategoryName, opt => opt.Ignore())
                .ForMember(dest => dest.Cost, opt => opt.Ignore())
                .ForMember(dest => dest.ProfitMargin, opt => opt.Ignore())
                .ForMember(dest => dest.ProfitAmount, opt => opt.Ignore());

            // CreateProductDto -> Product (constructor kullanılacak)
            // UpdateProductDto -> Product (setter metodları kullanılacak)

            // Product -> ProductLookupDto (dropdown için)
            CreateMap<Product, ProductLookupDto>();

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
