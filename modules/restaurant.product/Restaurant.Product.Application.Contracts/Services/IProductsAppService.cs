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

        /// <summary>Aktif ürün varyantlarını getirir.</summary>
        Task<List<ProductLookupDto>> GetLookupAsync();

        Task<ProductDto> CreateAsync(CreateProductDto input);

        Task<ProductDto> UpdateAsync(Guid id, UpdateProductDto input);

        Task DeleteAsync(Guid id);

        Task<ProductDto> ActivateAsync(Guid id);

        Task<ProductDto> DeactivateAsync(Guid id);

        /// <summary>Ürünün o anki şubedeki maliyet geçmişini getirir.</summary>
        Task<List<ProductCostSnapshotDto>> GetCostHistoryAsync(Guid id, DateTime? fromDate = null, DateTime? toDate = null);

        /// <summary>Ürüne atanmış modifier grubu ID'lerini getirir.</summary>
        Task<List<Guid>> GetModifierGroupIdsAsync(Guid id);

        Task SetModifierGroupsAsync(Guid id, List<Guid> modifierGroupIds);

        /// <summary>Sipariş verilirken ürünün seçilebileceği modifier gruplarını getirir.</summary>
        Task<List<ModifierGroupDto>> GetModifierGroupsForBranchAsync(Guid id, Guid organizationUnitId);
    }
}
