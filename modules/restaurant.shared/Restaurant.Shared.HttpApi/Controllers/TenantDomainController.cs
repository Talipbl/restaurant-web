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
    /// bkz. REST-239/241/242 - kiracıya bağlanmış özel alan adları. Host-only (bkz. SharedPermissions.TenantDomains).
    ///
    /// IsMetadataEnabled=false: host-only bir yönetim yüzeyi olduğundan Swagger/api-definition'da
    /// YER ALMAZ - kiracı geliştiricisinin hiç çağıramayacağı işlemler genel API sözleşmesini
    /// kirletmesin diye (TenantQuotaUsageAppService İLE AYNI gerekçe). Bu bir GÜVENLİK önlemi
    /// DEĞİLDİR - koruma [Authorize] + MultiTenancySides.Host iznindedir; bu yalnızca dokümantasyon
    /// hijyenidir. Uç noktalar normal çalışmaya devam eder.
    /// DİKKAT: [RemoteService(false)] (IsEnabled=false) KULLANILMAMALI - manuel controller'da
    /// gizleme GARANTİSİ VERMEZ, yalnızca ABP convention'ını atlar.
    /// Yan etki: bu controller artık dinamik JS proxy'sinde (controllers.tenantDomain.*) de
    /// üretilmez; ileride bir ön yüz yazılırsa düz fetch/HTTP ile çağrılmalıdır.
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
