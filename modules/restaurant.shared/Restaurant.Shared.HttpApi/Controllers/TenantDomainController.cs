using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.MultiTenancy;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    /// <summary>
    /// Host için kiracıya bağlı özel alan adı yönetimi.
    /// Swagger'da yer almaz.
    /// </summary>
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [Authorize]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName, IsMetadataEnabled = false)]
    [Route("api/shared/tenant-domains")]
    public class TenantDomainController : AbpControllerBase, ITenantDomainAppService
    {
        private readonly ITenantDomainAppService _tenantDomainAppService;

        public TenantDomainController(ITenantDomainAppService tenantDomainAppService)
        {
            _tenantDomainAppService = tenantDomainAppService;
        }

        [HttpGet]
        public Task<List<TenantDomainDto>> GetListAsync([FromQuery] Guid tenantId)
        {
            return _tenantDomainAppService.GetListAsync(tenantId);
        }

        [HttpPost]
        public Task<TenantDomainDto> CreateAsync(CreateTenantDomainDto input)
        {
            return _tenantDomainAppService.CreateAsync(input);
        }

        [HttpDelete("{id}")]
        public Task DeleteAsync(Guid id)
        {
            return _tenantDomainAppService.DeleteAsync(id);
        }

        [HttpPost("{id}/set-primary")]
        public Task<TenantDomainDto> SetPrimaryAsync(Guid id)
        {
            return _tenantDomainAppService.SetPrimaryAsync(id);
        }

        [HttpPost("{id}/verify")]
        public Task<VerifyTenantDomainResultDto> VerifyAsync(Guid id)
        {
            return _tenantDomainAppService.VerifyAsync(id);
        }
    }
}
