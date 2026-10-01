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
    /// Modifiye gruplarının POS yüzeyi (yalnız okuma). Grup, seçenek ve şube bazlı ek ücret
    /// yönetimi <c>ModifierGroupAdminController</c>'dadır ve yalnız bulut host'unda
    /// yayınlanır (bkz. REST-325).
    ///
    /// <para>
    /// Şube bazlı seçenek ayarı (<c>ModifierOptionOrganizationUnit</c>) satış tutarını doğrudan
    /// etkiler ve kutuya katalog snapshot'ıyla iner; kutuda değiştirilmesi buluttaki tutarla
    /// ayrışma üretirdi.
    /// </para>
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

        /// <summary>
        /// Tanımlı tüm değiştirici (modifier) gruplarının listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<List<ModifierGroupDto>> GetListAsync()
        {
            return await _modifierGroupsAppService.GetListAsync();
        }

        /// <summary>
        /// Belirtilen kimliğe sahip değiştirici grubunu getirir.
        /// </summary>
        [HttpGet("{id}")]
        public async Task<ModifierGroupDto> GetAsync(Guid id)
        {
            return await _modifierGroupsAppService.GetAsync(id);
        }

        /// <summary>
        /// Belirtilen değiştirici seçeneğine ait şube ayarlarını getirir.
        /// </summary>
        [HttpGet("options/{optionId}/branch-settings")]
        public async Task<List<ModifierOptionOrganizationUnitDto>> GetOptionBranchSettingsAsync(Guid optionId)
        {
            return await _modifierGroupsAppService.GetOptionBranchSettingsAsync(optionId);
        }
    }
}
