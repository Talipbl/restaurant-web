using Restaurant.Products.Dtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Products.Services
{
    public interface IProductCategoryAppService : IApplicationService
    {
        Task<ProductCategoryDto> GetAsync(Guid id);

        Task<PagedResultDto<ProductCategoryDto>> GetListAsync(GetProductCategoryListInput input);

        Task<List<ProductCategoryLookupDto>> GetLookupAsync();

        Task<ProductCategoryDto> CreateAsync(CreateProductCategoryDto input);

        Task<ProductCategoryDto> UpdateAsync(Guid id, UpdateProductCategoryDto input);

        Task DeleteAsync(Guid id);

        Task<ProductCategoryDto> ActivateAsync(Guid id);

        Task<ProductCategoryDto> DeactivateAsync(Guid id);

        Task<List<VariantCategoryDto>> GetVariantCategoriesAsync(List<Guid> productVariantIds);
    }
}
