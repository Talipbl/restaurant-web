using Microsoft.AspNetCore.Mvc;
using Restaurant.Products.Dtos;
using Restaurant.Products.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Products.Controllers
{
    /// <summary>
    /// bkz. REST-183 - modifier gruplarının (paylaşılan master data) CRUD'u. ProductController İLE
    /// AYNI manuel-controller deseni (bu projede JS istemcisi yalnızca elle bakımı yapılan
    /// client-proxies dosyalarından çağırıyor - ABP'nin conventional dynamic route'u JS tarafında
    /// kullanılmıyor).
    /// </summary>
    [Area(ProductRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = ProductRemoteServiceConsts.RemoteServiceName)]
    [Route("api/modifier-groups")]
    public class ModifierGroupController : AbpControllerBase
    {
        private readonly IModifierGroupsAppService _modifierGroupsAppService;

        public ModifierGroupController(IModifierGroupsAppService modifierGroupsAppService)
        {
            _modifierGroupsAppService = modifierGroupsAppService;
        }

        [HttpGet]
        public async Task<List<ModifierGroupDto>> GetListAsync()
        {
            return await _modifierGroupsAppService.GetListAsync();
        }

        [HttpGet("{id}")]
        public async Task<ModifierGroupDto> GetAsync(Guid id)
        {
            return await _modifierGroupsAppService.GetAsync(id);
        }

        [HttpPost]
        public async Task<ModifierGroupDto> CreateAsync([FromBody] CreateOrUpdateModifierGroupDto input)
        {
            return await _modifierGroupsAppService.CreateAsync(input);
        }

        [HttpPut("{id}")]
        public async Task<ModifierGroupDto> UpdateAsync(Guid id, [FromBody] CreateOrUpdateModifierGroupDto input)
        {
            return await _modifierGroupsAppService.UpdateAsync(id, input);
        }

        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _modifierGroupsAppService.DeleteAsync(id);
        }

        [HttpPost("{id}/activate")]
        public async Task<ModifierGroupDto> ActivateAsync(Guid id)
        {
            return await _modifierGroupsAppService.ActivateAsync(id);
        }

        [HttpPost("{id}/deactivate")]
        public async Task<ModifierGroupDto> DeactivateAsync(Guid id)
        {
            return await _modifierGroupsAppService.DeactivateAsync(id);
        }

        [HttpGet("options/{optionId}/branch-settings")]
        public async Task<List<ModifierOptionOrganizationUnitDto>> GetOptionBranchSettingsAsync(Guid optionId)
        {
            return await _modifierGroupsAppService.GetOptionBranchSettingsAsync(optionId);
        }

        [HttpPut("options/{optionId}/branch-settings")]
        public async Task<ModifierOptionOrganizationUnitDto> SetOptionBranchSettingAsync(Guid optionId, [FromBody] SetModifierOptionBranchSettingDto input)
        {
            return await _modifierGroupsAppService.SetOptionBranchSettingAsync(optionId, input);
        }

        [HttpDelete("options/branch-settings/{id}")]
        public async Task DeleteOptionBranchSettingAsync(Guid id)
        {
            await _modifierGroupsAppService.DeleteOptionBranchSettingAsync(id);
        }
    }
}
