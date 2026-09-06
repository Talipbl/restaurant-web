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
    /// <summary>bkz. REST-185 - kampanyaların (paylaşılan master data) CRUD'u. MenuController İLE AYNI desen.</summary>
    [Area(ProductRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = ProductRemoteServiceConsts.RemoteServiceName)]
    [Route("api/campaigns")]
    public class CampaignController : AbpControllerBase
    {
        private readonly ICampaignsAppService _campaignsAppService;

        public CampaignController(ICampaignsAppService campaignsAppService)
        {
            _campaignsAppService = campaignsAppService;
        }

        /// <summary>
        /// Tanımlı tüm kampanyaların listesini getirir.
        /// </summary>
        [HttpGet]
        public async Task<List<CampaignDto>> GetListAsync()
        {
            return await _campaignsAppService.GetListAsync();
        }

        /// <summary>
        /// Belirtilen kimliğe sahip kampanyayı getirir.
        /// </summary>
        [HttpGet("{id}")]
        public async Task<CampaignDto> GetAsync(Guid id)
        {
            return await _campaignsAppService.GetAsync(id);
        }

        /// <summary>
        /// Yeni bir kampanya oluşturur.
        /// </summary>
        [HttpPost]
        public async Task<CampaignDto> CreateAsync([FromBody] CreateOrUpdateCampaignDto input)
        {
            return await _campaignsAppService.CreateAsync(input);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip kampanyayı günceller.
        /// </summary>
        [HttpPut("{id}")]
        public async Task<CampaignDto> UpdateAsync(Guid id, [FromBody] CreateOrUpdateCampaignDto input)
        {
            return await _campaignsAppService.UpdateAsync(id, input);
        }

        /// <summary>
        /// Belirtilen kimliğe sahip kampanyayı siler.
        /// </summary>
        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _campaignsAppService.DeleteAsync(id);
        }

        /// <summary>
        /// Kampanyayı aktif duruma getirir.
        /// </summary>
        [HttpPost("{id}/activate")]
        public async Task<CampaignDto> ActivateAsync(Guid id)
        {
            return await _campaignsAppService.ActivateAsync(id);
        }

        /// <summary>
        /// Kampanyayı pasif duruma getirir.
        /// </summary>
        [HttpPost("{id}/deactivate")]
        public async Task<CampaignDto> DeactivateAsync(Guid id)
        {
            return await _campaignsAppService.DeactivateAsync(id);
        }
    }
}
