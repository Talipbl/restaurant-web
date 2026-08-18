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

        [HttpGet]
        public async Task<List<CampaignDto>> GetListAsync()
        {
            return await _campaignsAppService.GetListAsync();
        }

        [HttpGet("{id}")]
        public async Task<CampaignDto> GetAsync(Guid id)
        {
            return await _campaignsAppService.GetAsync(id);
        }

        [HttpPost]
        public async Task<CampaignDto> CreateAsync([FromBody] CreateOrUpdateCampaignDto input)
        {
            return await _campaignsAppService.CreateAsync(input);
        }

        [HttpPut("{id}")]
        public async Task<CampaignDto> UpdateAsync(Guid id, [FromBody] CreateOrUpdateCampaignDto input)
        {
            return await _campaignsAppService.UpdateAsync(id, input);
        }

        [HttpDelete("{id}")]
        public async Task DeleteAsync(Guid id)
        {
            await _campaignsAppService.DeleteAsync(id);
        }

        [HttpPost("{id}/activate")]
        public async Task<CampaignDto> ActivateAsync(Guid id)
        {
            return await _campaignsAppService.ActivateAsync(id);
        }

        [HttpPost("{id}/deactivate")]
        public async Task<CampaignDto> DeactivateAsync(Guid id)
        {
            return await _campaignsAppService.DeactivateAsync(id);
        }
    }
}
