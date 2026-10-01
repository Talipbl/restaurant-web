using Restaurant.Products.Dtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Products.Services
{
    /// <summary>
    /// Ürüne eklenebilecek opsiyon gruplarının yönetimi için servis arayüzü.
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

        /// <summary>Bir opsiyonun tanımlı TÜM şube satış uygunluğu/fiyat satırlarını getirir.</summary>
        Task<List<ModifierOptionOrganizationUnitDto>> GetOptionBranchSettingsAsync(Guid modifierOptionId);

        Task<ModifierOptionOrganizationUnitDto> SetOptionBranchSettingAsync(Guid modifierOptionId, SetModifierOptionBranchSettingDto input);

        Task DeleteOptionBranchSettingAsync(Guid id);
    }
}
