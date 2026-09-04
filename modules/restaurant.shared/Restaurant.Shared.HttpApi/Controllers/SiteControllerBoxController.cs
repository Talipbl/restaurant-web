using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    /// <summary>
    /// bkz. REST-281 - şube kutusu kayıt defteri. ABP'nin conventional auto-routing'i bu projede
    /// kapalı olduğu için controller el ile yazılır.
    ///
    /// Rota iki gruba ayrılır ve bu ayrım kasıtlıdır: <c>api/shared/site-controllers/...</c>
    /// yöneticinin çağırdığı yönetim uç noktalarıdır; <c>api/shared/site-controllers/enroll</c> ve
    /// <c>/heartbeat</c> ise sahadaki kutunun çağırdığı, kullanıcı oturumu olmayan uç noktalardır.
    /// Kutu tarafındaki API beyaz listesi de bu ayrımı görebilmelidir.
    /// </summary>
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/shared/site-controllers")]
    public class SiteControllerBoxController : AbpControllerBase
    {
        private readonly ISiteControllerBoxAppService _siteControllerBoxAppService;

        public SiteControllerBoxController(ISiteControllerBoxAppService siteControllerBoxAppService)
        {
            _siteControllerBoxAppService = siteControllerBoxAppService;
        }

        /// <summary>Kiracının tüm şube kutuları ve son bilinen sağlıkları.</summary>
        [HttpGet]
        public Task<List<SiteControllerBoxDto>> GetListAsync()
        {
            return _siteControllerBoxAppService.GetListAsync();
        }

        [HttpGet("{id}")]
        public Task<SiteControllerBoxDto> GetAsync(Guid id)
        {
            return _siteControllerBoxAppService.GetAsync(id);
        }

        [HttpPost]
        public Task<SiteControllerBoxDto> CreateAsync([FromBody] CreateSiteControllerBoxDto input)
        {
            return _siteControllerBoxAppService.CreateAsync(input);
        }

        [HttpPut("{id}")]
        public Task<SiteControllerBoxDto> UpdateAsync(Guid id, [FromBody] UpdateSiteControllerBoxDto input)
        {
            return _siteControllerBoxAppService.UpdateAsync(id, input);
        }

        /// <summary>Tek kullanımlık provizyon token'ı üretir. Düz metin yalnızca bu cevapta döner.</summary>
        [HttpPost("{id}/enrollment-token")]
        public Task<SiteControllerSecretDto> IssueEnrollmentTokenAsync(Guid id)
        {
            return _siteControllerBoxAppService.IssueEnrollmentTokenAsync(id);
        }

        /// <summary>Kimlik sırrını döndürür; eski sır anında geçersizleşir.</summary>
        [HttpPost("{id}/rotate-credential")]
        public Task<SiteControllerSecretDto> RotateCredentialAsync(Guid id)
        {
            return _siteControllerBoxAppService.RotateCredentialAsync(id);
        }

        /// <summary>Kutunun kimliğini iptal eder.</summary>
        [HttpPost("{id}/revoke")]
        public Task<SiteControllerBoxDto> RevokeAsync(Guid id, [FromBody] RevokeSiteControllerBoxDto input)
        {
            return _siteControllerBoxAppService.RevokeAsync(id, input);
        }

        /* ========================================
         * KUTUNUN ÇAĞIRDIĞI UÇ NOKTALAR
         * ======================================== */

        /// <summary>Kutu, provizyon token'ıyla kalıcı kimlik sırrını alır. Kullanıcı oturumu gerektirmez.</summary>
        [HttpPost("enroll")]
        public Task<SiteControllerSecretDto> EnrollAsync([FromBody] EnrollSiteControllerBoxDto input)
        {
            return _siteControllerBoxAppService.EnrollAsync(input);
        }

        /// <summary>
        /// Kutunun sağlık bildirimi. Reddedilen heartbeat HTTP hatası DEĞİL, <c>Accepted=false</c>
        /// olarak döner — kutu "ulaşamıyorum" ile "tanınmıyorum" durumlarını ayırt edebilmelidir.
        /// </summary>
        [HttpPost("heartbeat")]
        public Task<SiteControllerHeartbeatResultDto> HeartbeatAsync([FromBody] SiteControllerHeartbeatDto input)
        {
            return _siteControllerBoxAppService.HeartbeatAsync(input);
        }
    }
}
