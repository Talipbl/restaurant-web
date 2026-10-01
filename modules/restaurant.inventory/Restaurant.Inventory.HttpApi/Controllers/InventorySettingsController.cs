using Microsoft.AspNetCore.Mvc;
using Restaurant.Inventory.Dtos.InventorySettingsDtos;
using Restaurant.Inventory.Services;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Inventory.Controllers
{
    /// <summary>
    /// Envanter ve stok modülü ayarlarının yönetimini sağlayan HTTP uç noktaları.
    /// </summary>
    [Area(InventoryRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = InventoryRemoteServiceConsts.RemoteServiceName)]
    [Route("api/inventory/settings")]
    public class InventorySettingsController : AbpControllerBase
    {
        private readonly IInventorySettingsAppService _inventorySettingsAppService;

        public InventorySettingsController(IInventorySettingsAppService inventorySettingsAppService)
        {
            _inventorySettingsAppService = inventorySettingsAppService;
        }

        /// <summary>
        /// Geçerli envanter modülü ayarlarını getirir.
        /// </summary>
        [HttpGet]
        public async Task<InventorySettingsDto> GetAsync()
        {
            return await _inventorySettingsAppService.GetAsync();
        }

        /// <summary>
        /// Envanter modülü ayarlarını günceller.
        /// </summary>
        [HttpPut]
        public async Task UpdateAsync([FromBody] UpdateInventorySettingsDto input)
        {
            await _inventorySettingsAppService.UpdateAsync(input);
        }
    }
}
