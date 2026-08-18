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

        /// <summary>bkz. REST-183 - ürüne atanmış modifier grubu ID'leri (ProductVariantsAppService.GetOrganizationUnitIdsAsync İLE AYNI desen).</summary>
        Task<List<Guid>> GetModifierGroupIdsAsync(Guid id);

        /// <summary>Diff-based set - ProductVariantsAppService.SetOrganizationUnitsAsync İLE AYNI desen.</summary>
        Task SetModifierGroupsAsync(Guid id, List<Guid> modifierGroupIds);

        /// <summary>
        /// bkz. REST-183b - sipariş satırı eklerken kullanılan, ŞUBEYE göre çözümlenmiş modifier
        /// grupları (yalnızca o şubede satışa açık opsiyonlar, ExtraCharge o şubenin değeri).
        /// </summary>
        Task<List<ModifierGroupDto>> GetModifierGroupsForBranchAsync(Guid id, Guid organizationUnitId);
    }
}
