using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Services;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    /// <summary>
    /// Host admin için kiracı profili yönetimi.
    /// Swagger'da gösterilmez.
    /// </summary>
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [Authorize]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName, IsMetadataEnabled = false)]
    [Route("api/shared/admin/tenant-profiles")]
    public class TenantProfileAdminController : AbpControllerBase
    {
        private readonly ITenantProfileAppService _tenantProfileAppService;

        public TenantProfileAdminController(ITenantProfileAppService tenantProfileAppService)
        {
            _tenantProfileAppService = tenantProfileAppService;
        }

        [HttpGet]
        public Task<PagedResultDto<TenantProfileListItemDto>> GetListAsync([FromQuery] GetTenantProfileListInput input)
        {
            return _tenantProfileAppService.GetListAsync(input);
        }

        [HttpGet("{tenantId}")]
        public Task<TenantProfileDto> GetForTenantAsync(Guid tenantId)
        {
            return _tenantProfileAppService.GetForTenantAsync(tenantId);
        }
    }
}
