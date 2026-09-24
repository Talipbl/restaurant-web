using Restaurant.Devices.Dtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// bkz. REST-322 - şube kutusunun <b>host</b> yüzeyi: envanter, provizyon, teşhis ve geçişin
    /// yürütülmesi.
    ///
    /// <para>
    /// Bütün uçlar host-only izinle korunur (<c>DevicesPermissions.HostBranchBoxes.*</c>), yani
    /// kiracı rollerine hiç verilemez. Controller'ı kutunun HTTP beyaz listesine girmez.
    /// </para>
    /// </summary>
    public interface IHostBranchBoxAppService : IApplicationService
    {
        /// <summary>Bütün kiracıların kutuları.</summary>
        Task<List<BranchBoxDto>> GetListAsync();

        Task<BranchBoxDto> GetAsync(Guid id);

        Task<BranchBoxDto> CreateAsync(HostCreateBranchBoxDto input);

        /// <summary>Kutu kaydında seçilebilecek şubeler: verilen kiracının organizasyon birimleri.</summary>
        Task<List<BranchBoxOrganizationUnitLookupDto>> GetTenantOrganizationUnitsAsync(Guid tenantId);

        Task<BranchBoxDto> UpdateAsync(Guid id, UpdateBranchBoxDto input);

        /// <summary>Tek kullanımlık provizyon token'ı üretir. Düz metin yalnızca burada döner.</summary>
        Task<BranchBoxSecretDto> IssueEnrollmentTokenAsync(Guid id);

        /// <summary>Kimlik sırrını döndürür; eski sır anında geçersizleşir.</summary>
        Task<BranchBoxSecretDto> RotateCredentialAsync(Guid id);

        /// <summary>Aktive EDİLMEMİŞ kutunun kimliğini iptal eder.</summary>
        Task<BranchBoxDto> RevokeAsync(Guid id, RevokeBranchBoxDto input);

        /// <summary>
        /// Şubenin yazma otoritesini kutuya devreder. Kiracı onayının tüketildiği yol
        /// <c>IBranchBootstrapAppService.ActivateAsync</c>'tir; bu uç onay sözleşmesinin
        /// dışındaki (bootstrap'a tabi olmayan) kutular içindir.
        /// </summary>
        Task<BranchBoxDto> ActivateAsync(Guid id);

        /// <summary>bkz. REST-321 - AKTİF kutunun acil iptali; şube kurtarma bekler hâle gelir.</summary>
        Task<BranchBoxDto> EmergencyRevokeAsync(Guid id, RevokeBranchBoxDto input);

        /// <summary>bkz. REST-321 - kurtarmayı tamamlar; şubenin bulut yazması yeniden açılır.</summary>
        Task<BranchBoxDto> CompleteRecoveryAsync(Guid id, RevokeBranchBoxDto input);

        /// <summary>bkz. REST-321 - şubenin sahipliğini değiştiren operasyonların izi.</summary>
        Task<List<BranchBoxLifecycleAuditLogDto>> GetLifecycleAuditLogsAsync(Guid id);
    }
}
