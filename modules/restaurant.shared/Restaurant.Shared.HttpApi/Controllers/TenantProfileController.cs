using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Services;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    /// <summary>
    /// bkz. REST-272 - kiracının KENDİ işletme profili. Onboarding wizard'ı (FED-174) ve
    /// Ayarlar › İşletme Profili ekranı (FED-175) bu uçları kullanır.
    ///
    /// Host tarafı (tüm kiracıların profilleri) AYRI bir controller'da: bkz.
    /// TenantProfileAdminController.
    /// </summary>
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [Authorize]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/shared/tenant-profile")]
    public class TenantProfileController : AbpControllerBase
    {
        private readonly ITenantProfileAppService _tenantProfileAppService;

        public TenantProfileController(ITenantProfileAppService tenantProfileAppService)
        {
            _tenantProfileAppService = tenantProfileAppService;
        }

        [HttpGet]
        public Task<TenantProfileDto> GetAsync()
        {
            return _tenantProfileAppService.GetAsync();
        }

        [HttpPut("contact")]
        public Task<TenantProfileDto> UpdateContactAsync(UpdateTenantProfileContactDto input)
        {
            return _tenantProfileAppService.UpdateContactAsync(input);
        }

        [HttpPut("company")]
        public Task<TenantProfileDto> UpdateCompanyAsync(UpdateTenantProfileCompanyDto input)
        {
            return _tenantProfileAppService.UpdateCompanyAsync(input);
        }

        [HttpPut("business")]
        public Task<TenantProfileDto> UpdateBusinessAsync(UpdateTenantProfileBusinessDto input)
        {
            return _tenantProfileAppService.UpdateBusinessAsync(input);
        }

        [HttpPut("billing")]
        public Task<TenantProfileDto> UpdateBillingAsync(UpdateTenantProfileBillingDto input)
        {
            return _tenantProfileAppService.UpdateBillingAsync(input);
        }

        [HttpPut("channels")]
        public Task<TenantProfileDto> UpdateChannelsAsync(UpdateTenantProfileChannelsDto input)
        {
            return _tenantProfileAppService.UpdateChannelsAsync(input);
        }

        /// <summary>bkz. REST-273 - yürürlükteki sözleşme sürümü ve metin adresleri.</summary>
        [HttpGet("terms")]
        public Task<LegalTermsDto> GetTermsAsync()
        {
            return _tenantProfileAppService.GetTermsAsync();
        }

        [HttpPost("terms/accept")]
        public Task<TenantProfileDto> AcceptTermsAsync(AcceptTermsDto input)
        {
            return _tenantProfileAppService.AcceptTermsAsync(input);
        }

        /// <summary>KVKK: pazarlama izni sonradan geri çekilebilmelidir.</summary>
        [HttpPut("marketing-consent")]
        public Task<TenantProfileDto> UpdateMarketingConsentAsync([FromQuery] bool marketingConsent)
        {
            return _tenantProfileAppService.UpdateMarketingConsentAsync(marketingConsent);
        }
    }
}
