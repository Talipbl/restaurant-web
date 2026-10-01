using Microsoft.AspNetCore.Mvc;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Products.Controllers
{
    /// <summary>
    /// bkz. REST-183 - modifiye gruplarının, seçeneklerinin ve şube bazlı ek ücretlerinin
    /// YÖNETİMİ; yalnız bulut host'unda yayınlanır (bkz. REST-325). POS'un okuma yüzeyi
    /// <see cref="ModifierGroupController"/>'dadır.
    /// </summary>
    [Area(ProductRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = ProductRemoteServiceConsts.RemoteServiceName)]
    [Route("api/modifier-groups")]
    public class ModifierGroupAdminController : AbpControllerBase
    {
        private readonly IModifierGroupsAppService _modifierGroupsAppService;

        public ModifierGroupAdminController(IModifierGroupsAppService modifierGroupsAppService)
        {
            _modifierGroupsAppService = modifierGroupsAppService;
        }

        /// <summary>
        /// Yeni bir değiştirici grubu oluşturur.
        /// </summary>
        [HttpPost]
        public async Task<ModifierGroupDto> CreateAsync([FromBody] CreateOrUpdateModifierGroupDto input)
        {
            return await _modifierGroupsAppService.CreateAsync(input);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip değiştirici grubunu günceller.
        /// </summary>
        [HttpPut("{id}")]
        public async Task<ModifierGroupDto> UpdateAsync(Guid id, [FromBody] CreateOrUpdateModifierGroupDto input)
        {
            return await _modifierGroupsAppService.UpdateAsync(id, input);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip değiştirici grubunu siler.
        /// </summary>
        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _modifierGroupsAppService.DeleteAsync(id);
        }

        /// <summary>
        /// Değiştirici grubunu aktif duruma getirir.
        /// </summary>
        [HttpPost("{id}/activate")]
        public async Task<ModifierGroupDto> ActivateAsync(Guid id)
        {
            return await _modifierGroupsAppService.ActivateAsync(id);
        }

        /// <summary>
        /// Değiştirici grubunu pasif duruma getirir.
        /// </summary>
        [HttpPost("{id}/deactivate")]
        public async Task<ModifierGroupDto> DeactivateAsync(Guid id)
        {
            return await _modifierGroupsAppService.DeactivateAsync(id);
        }

        /// <summary>
        /// Değiştirici seçeneği için şube bazlı ayar ve fiyat tanımlar veya günceller.
        /// </summary>
        [HttpPut("options/{optionId}/branch-settings")]
        public async Task<ModifierOptionOrganizationUnitDto> SetOptionBranchSettingAsync(Guid optionId, [FromBody] SetModifierOptionBranchSettingDto input)
        {
            return await _modifierGroupsAppService.SetOptionBranchSettingAsync(optionId, input);
        }

        /// <summary>
        /// Değiştirici seçeneğine ait şube bazlı ayarı siler.
        /// </summary>
        [HttpDelete("options/branch-settings/{id}")]
        public async Task DeleteOptionBranchSettingAsync(Guid id)
        {
            await _modifierGroupsAppService.DeleteOptionBranchSettingAsync(id);
        }
    }
}
