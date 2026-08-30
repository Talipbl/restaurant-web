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
    /// bkz. REST-272 - host admin'in kiracı profillerine erişimi (FED-176).
    ///
    /// IsMetadataEnabled=false: TenantDomainController İLE AYNI gerekçe - host-only bir yönetim
    /// yüzeyi olduğundan Swagger/api-definition'da yer almaz; kiracı geliştiricisinin hiç
    /// çağıramayacağı işlemler genel API sözleşmesini kirletmesin. Bu bir GÜVENLİK önlemi
    /// DEĞİLDİR - koruma SharedPermissions.TenantProfiles.ViewAll iznindedir ve o izin
    /// MultiTenancySides.Host ile tanımlı olduğu için hiçbir kiracıya verilemez.
    ///
    /// Kiracının kendi profili AYRI controller'da (TenantProfileController) ve o Swagger'da
    /// görünür.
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
