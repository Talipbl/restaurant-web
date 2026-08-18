using Restaurant.Products.Dtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Products.Services
{
    /// <summary>
    /// bkz. REST-183 - modifier gruplarının (master data) CRUD'u. Ürünlere ATAMA
    /// (IProductsAppService.GetModifierGroupIdsAsync/SetModifierGroupsAsync) BURADA DEĞİL -
    /// ProductVariantsAppService'in Şubeler ataması İLE AYNI ayrım (varlığın kendisi ile bir
    /// başka aggregate'e atanması ayrı sorumluluklardır).
    /// </summary>
    public interface IModifierGroupsAppService : IApplicationService
    {
        Task<List<ModifierGroupDto>> GetListAsync();

        Task<ModifierGroupDto> GetAsync(Guid id);

        Task<ModifierGroupDto> CreateAsync(CreateOrUpdateModifierGroupDto input);

        Task<ModifierGroupDto> UpdateAsync(Guid id, CreateOrUpdateModifierGroupDto input);

        Task DeleteAsync(Guid id);

        Task<ModifierGroupDto> ActivateAsync(Guid id);

        Task<ModifierGroupDto> DeactivateAsync(Guid id);

        /// <summary>bkz. REST-183b - bir opsiyonun tanımlı TÜM şube satış uygunluğu/fiyat satırları.</summary>
        Task<List<ModifierOptionOrganizationUnitDto>> GetOptionBranchSettingsAsync(Guid modifierOptionId);

        /// <summary>Upsert - aynı OrganizationUnitId ile ikinci çağrı var olan satırı günceller.</summary>
        Task<ModifierOptionOrganizationUnitDto> SetOptionBranchSettingAsync(Guid modifierOptionId, SetModifierOptionBranchSettingDto input);

        Task DeleteOptionBranchSettingAsync(Guid id);
    }
}
