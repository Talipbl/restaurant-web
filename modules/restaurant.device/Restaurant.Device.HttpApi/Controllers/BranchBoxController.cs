using Microsoft.AspNetCore.Mvc;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Auditing;

namespace Restaurant.Devices.Controllers
{
    /// <summary>
    /// bkz. REST-281 - şube kutusu kayıt defteri. ABP'nin conventional auto-routing'i bu projede
    /// kapalı olduğu için controller el ile yazılır.
    ///
    /// Rota iki gruba ayrılır ve bu ayrım kasıtlıdır: <c>api/shared/branch-boxes/...</c>
    /// yöneticinin çağırdığı yönetim uç noktalarıdır; <c>api/shared/branch-boxes/enroll</c> ve
    /// <c>/heartbeat</c> ise sahadaki kutunun çağırdığı, kullanıcı oturumu olmayan uç noktalardır.
    /// Kutu tarafındaki API beyaz listesi de bu ayrımı görebilmelidir.
    /// </summary>
    [Area(DevicesRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = DevicesRemoteServiceConsts.RemoteServiceName)]
    [Route("api/devices/branch-boxes")]
    public class BranchBoxController : AbpControllerBase
    {
        private readonly IBranchBoxAppService _branchBoxBoxAppService;

        public BranchBoxController(IBranchBoxAppService branchBoxBoxAppService)
        {
            _branchBoxBoxAppService = branchBoxBoxAppService;
        }

        /// <summary>Kiracının tüm şube kutuları ve son bilinen sağlıkları.</summary>
        [HttpGet]
        public Task<List<BranchBoxDto>> GetListAsync()
        {
            return _branchBoxBoxAppService.GetListAsync();
        }

        [HttpGet("{id}")]
        public Task<BranchBoxDto> GetAsync(Guid id)
        {
            return _branchBoxBoxAppService.GetAsync(id);
        }

        [HttpPost]
        public Task<BranchBoxDto> CreateAsync([FromBody] CreateBranchBoxDto input)
        {
            return _branchBoxBoxAppService.CreateAsync(input);
        }

        [HttpPut("{id}")]
        public Task<BranchBoxDto> UpdateAsync(Guid id, [FromBody] UpdateBranchBoxDto input)
        {
            return _branchBoxBoxAppService.UpdateAsync(id, input);
        }

        /// <summary>Tek kullanımlık provizyon token'ı üretir. Düz metin yalnızca bu cevapta döner.</summary>
        [HttpPost("{id}/enrollment-token")]
        [DisableAuditing]
        public Task<BranchBoxSecretDto> IssueEnrollmentTokenAsync(Guid id)
        {
            return _branchBoxBoxAppService.IssueEnrollmentTokenAsync(id);
        }

        /// <summary>Kimlik sırrını döndürür; eski sır anında geçersizleşir.</summary>
        [HttpPost("{id}/rotate-credential")]
        [DisableAuditing]
        public Task<BranchBoxSecretDto> RotateCredentialAsync(Guid id)
        {
            return _branchBoxBoxAppService.RotateCredentialAsync(id);
        }

        /// <summary>Kutunun kimliğini iptal eder.</summary>
        [HttpPost("{id}/revoke")]
        public Task<BranchBoxDto> RevokeAsync(Guid id, [FromBody] RevokeBranchBoxDto input)
        {
            return _branchBoxBoxAppService.RevokeAsync(id, input);
        }

        /// <summary>
        /// bkz. REST-319 - şubenin yazma otoritesini kutuya devreder. Yalnız başlangıç aktarımı
        /// tamamlanıp doğrulanmış bir kutu aktive edilebilir.
        /// </summary>
        [HttpPost("{id}/activate")]
        public Task<BranchBoxDto> ActivateAsync(Guid id)
        {
            return _branchBoxBoxAppService.ActivateAsync(id);
        }

        /// <summary>
        /// bkz. REST-321 - AKTİF kutunun acil iptali. Ayrı izin ve zorunlu gerekçe ister;
        /// şubeyi kurtarma bekler hâle getirir ama <b>tek başına şubeyi durdurmaz</b>.
        /// </summary>
        [HttpPost("{id}/emergency-revoke")]
        public Task<BranchBoxDto> EmergencyRevokeAsync(Guid id, [FromBody] RevokeBranchBoxDto input)
        {
            return _branchBoxBoxAppService.EmergencyRevokeAsync(id, input);
        }

        /// <summary>bkz. REST-321 - kurtarmayı tamamlar; şubenin bulut yazması yeniden açılır.</summary>
        [HttpPost("{id}/complete-recovery")]
        public Task<BranchBoxDto> CompleteRecoveryAsync(Guid id, [FromBody] RevokeBranchBoxDto input)
        {
            return _branchBoxBoxAppService.CompleteRecoveryAsync(id, input);
        }

        /// <summary>bkz. REST-321 - şubenin sahipliğini değiştiren operasyonların izi (reddedilenler dâhil).</summary>
        [HttpGet("{id}/lifecycle-audit-logs")]
        public Task<List<BranchBoxLifecycleAuditLogDto>> GetLifecycleAuditLogsAsync(Guid id)
        {
            return _branchBoxBoxAppService.GetLifecycleAuditLogsAsync(id);
        }

        /* ========================================
         * KUTUNUN ÇAĞIRDIĞI UÇ NOKTALAR
         * ======================================== */

        /// <summary>Kutu, provizyon token'ıyla kalıcı kimlik sırrını alır. Kullanıcı oturumu gerektirmez.</summary>
        [HttpPost("enroll")]
        [DisableAuditing]
        public Task<EnrollBranchBoxResultDto> EnrollAsync([FromBody] EnrollBranchBoxDto input)
        {
            return _branchBoxBoxAppService.EnrollAsync(input);
        }

        /// <summary>
        /// Kutunun sağlık bildirimi. Reddedilen heartbeat HTTP hatası DEĞİL, <c>Accepted=false</c>
        /// olarak döner — kutu "ulaşamıyorum" ile "tanınmıyorum" durumlarını ayırt edebilmelidir.
        /// </summary>
        [HttpPost("heartbeat")]
        [DisableAuditing]
        public Task<BranchBoxHeartbeatResultDto> HeartbeatAsync([FromBody] BranchBoxHeartbeatDto input)
        {
            return _branchBoxBoxAppService.HeartbeatAsync(input);
        }
    }
}
