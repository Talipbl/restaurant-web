using Restaurant.Products.Dtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Products.Services
{
    public interface IProductsAppService : IApplicationService
    {
        Task<ProductDto> GetAsync(Guid id);

        Task<PagedResultDto<ProductDto>> GetListAsync(GetProductListInput input);

        Task<List<ProductLookupDto>> GetLookupAsync();

        Task<ProductDto> CreateAsync(CreateProductDto input);

        Task<ProductDto> UpdateAsync(Guid id, UpdateProductDto input);

        Task DeleteAsync(Guid id);

        Task<ProductDto> ActivateAsync(Guid id);

        Task<ProductDto> DeactivateAsync(Guid id);

        /// <summary>bkz. REST-201 - ürünün (o anki şubede) maliyet geçmişi, tarihe göre artan sıralı.</summary>
        Task<List<ProductCostSnapshotDto>> GetCostHistoryAsync(Guid id, DateTime? fromDate = null, DateTime? toDate = null);
    }
}
