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
    /// Kampanyaların POS yüzeyi (yalnız okuma). Yönetim fiilleri
    /// <c>CampaignAdminController</c>'dadır ve yalnız bulut host'unda yayınlanır
    /// (bkz. REST-325).
    /// </summary>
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
    }
}
