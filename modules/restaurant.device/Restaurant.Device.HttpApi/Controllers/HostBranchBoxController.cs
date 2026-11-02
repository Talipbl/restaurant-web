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
    /// Şube kutusunun <b>host</b> uçları: envanter, provizyon, teşhis ve geçişin
    /// yürütülmesi.
    ///
    /// <para>
    /// Önek bilinçli olarak <c>api/host/...</c>: kutunun LAN'a açtığı API beyaz listesi önek
    /// eşlemesiyle çalıştığı için (<c>ApiAllowListMiddleware</c>), host yönetiminin kutuda
    /// açılması <b>önek düzeyinde</b> imkânsız olur. Aynı controller'ı kiracı önekine koymak,
    /// beyaz listeye bir gün eklenen tek bir satırın host yönetimini şube LAN'ına açması
    /// demek olurdu.
    /// </para>
    /// </summary>
    [Area(DevicesRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = DevicesRemoteServiceConsts.RemoteServiceName)]
    [Route("api/host/devices/branch-boxes")]
    public class HostBranchBoxController : AbpControllerBase
    {
        private readonly IHostBranchBoxAppService _hostBranchBoxAppService;

        public HostBranchBoxController(IHostBranchBoxAppService hostBranchBoxAppService)
        {
            _hostBranchBoxAppService = hostBranchBoxAppService;
        }

        /// <summary>Bütün kiracıların kutuları ve son bilinen sağlıkları.</summary>
        [HttpGet]
        public Task<List<BranchBoxDto>> GetListAsync()
        {
            return _hostBranchBoxAppService.GetListAsync();
        }

        [HttpGet("{id}")]
        public Task<BranchBoxDto> GetAsync(Guid id)
        {
            return _hostBranchBoxAppService.GetAsync(id);
        }

        [HttpPost]
        public Task<BranchBoxDto> CreateAsync([FromBody] HostCreateBranchBoxDto input)
        {
            return _hostBranchBoxAppService.CreateAsync(input);
        }

        /// <summary>Kutu kaydında seçilebilecek şubeler: kiracının organizasyon birimleri.</summary>
        [HttpGet("tenants/{tenantId}/organization-units")]
        public Task<List<BranchBoxOrganizationUnitLookupDto>> GetTenantOrganizationUnitsAsync(Guid tenantId)
        {
            return _hostBranchBoxAppService.GetTenantOrganizationUnitsAsync(tenantId);
        }

        [HttpPut("{id}")]
        public Task<BranchBoxDto> UpdateAsync(Guid id, [FromBody] UpdateBranchBoxDto input)
        {
            return _hostBranchBoxAppService.UpdateAsync(id, input);
        }

        /// <summary>Tek kullanımlık provizyon token'ı üretir. Düz metin yalnızca bu cevapta döner.</summary>
        [HttpPost("{id}/enrollment-token")]
        [DisableAuditing]
        public Task<BranchBoxSecretDto> IssueEnrollmentTokenAsync(Guid id)
        {
            return _hostBranchBoxAppService.IssueEnrollmentTokenAsync(id);
        }

        /// <summary>
        /// Kurulum dosyasının içeriği; arayüz <c>branchbox-install.json</c> adıyla kaydeder.
        /// <c>Pending</c> kutuda yeni bir enrollment token'ı taşır, düz metin yalnız bu cevapta döner.
        /// </summary>
        [HttpPost("{id}/install-file")]
        [DisableAuditing]
        public Task<BranchBoxInstallFileDto> GetInstallFileAsync(Guid id)
        {
            return _hostBranchBoxAppService.GetInstallFileAsync(id);
        }

        /// <summary>Kutu kurulum paketinde seçilebilen sürümler; en yeni yayın başta.</summary>
        [HttpGet("install-package/releases")]
        public Task<List<BranchBoxInstallableReleaseDto>> GetInstallableReleasesAsync()
        {
            return _hostBranchBoxAppService.GetInstallableReleasesAsync();
        }

        /// <summary>
        /// Kutu kurulum paketi (zip). <c>POST</c>, çünkü <c>Pending</c> kutuda her indirme yeni token
        /// üretir ve öncekini geçersiz kılar: yan etkili isteği tarayıcının ön yüklemesi tetiklememeli.
        /// <c>File</c> ile döner: <c>IRemoteStreamContent</c> dönünce bu controller'da gövde akış yerine
        /// akışın tanımı (JSON) olarak yazılıyordu.
        /// </summary>
        [HttpPost("{id}/install-package")]
        [DisableAuditing]
        public async Task<IActionResult> GetInstallPackageAsync(Guid id, [FromBody] GetBranchBoxInstallPackageDto input)
        {
            var content = await _hostBranchBoxAppService.GetInstallPackageAsync(id, input);
            return File(content.GetStream(), content.ContentType, content.FileName);
        }

        /// <summary>Kimlik sırrını döndürür; eski sır anında geçersizleşir.</summary>
        [HttpPost("{id}/rotate-credential")]
        [DisableAuditing]
        public Task<BranchBoxSecretDto> RotateCredentialAsync(Guid id)
        {
            return _hostBranchBoxAppService.RotateCredentialAsync(id);
        }

        /// <summary>Aktive EDİLMEMİŞ kutunun kimliğini iptal eder.</summary>
        [HttpPost("{id}/revoke")]
        public Task<BranchBoxDto> RevokeAsync(Guid id, [FromBody] RevokeBranchBoxDto input)
        {
            return _hostBranchBoxAppService.RevokeAsync(id, input);
        }

        /// <summary>AKTİF kutunun acil iptali; zorunlu gerekçe.</summary>
        [HttpPost("{id}/emergency-revoke")]
        public Task<BranchBoxDto> EmergencyRevokeAsync(Guid id, [FromBody] RevokeBranchBoxDto input)
        {
            return _hostBranchBoxAppService.EmergencyRevokeAsync(id, input);
        }

        /// <summary>Kurtarmayı tamamlar; şubenin bulut yazması yeniden açılır.</summary>
        [HttpPost("{id}/complete-recovery")]
        public Task<BranchBoxDto> CompleteRecoveryAsync(Guid id, [FromBody] RevokeBranchBoxDto input)
        {
            return _hostBranchBoxAppService.CompleteRecoveryAsync(id, input);
        }

        /// <summary>Şubenin sahipliğini değiştiren operasyonların izi (reddedilenler dâhil).</summary>
        [HttpGet("{id}/lifecycle-audit-logs")]
        public Task<List<BranchBoxLifecycleAuditLogDto>> GetLifecycleAuditLogsAsync(Guid id)
        {
            return _hostBranchBoxAppService.GetLifecycleAuditLogsAsync(id);
        }
    }
}
