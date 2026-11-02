using Restaurant.Devices.Dtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;
using Volo.Abp.Content;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// Şube kutusunun <b>host</b> yüzeyi: envanter, provizyon, teşhis ve geçişin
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

        /// <summary>
        /// Kurulum dosyası: kiracı, şube, kutu kimliği, bulut adresi ve — kutu <c>Pending</c>
        /// ise — yeni bir enrollment token'ı (öncekiler geçersiz olur). <c>Revoked</c> kutuda reddedilir.
        /// </summary>
        Task<BranchBoxInstallFileDto> GetInstallFileAsync(Guid id);

        /// <summary>Kutu kurulum paketinde seçilebilen sürümler; en yeni yayın başta.</summary>
        Task<List<BranchBoxInstallableReleaseDto>> GetInstallableReleasesAsync();

        /// <summary>
        /// Kutu kurulum paketi: seçilen sürümün genel kurulum paketi ve köküne eklenmiş kurulum
        /// dosyası. Token kuralı <see cref="GetInstallFileAsync"/> ile aynıdır.
        /// </summary>
        Task<IRemoteStreamContent> GetInstallPackageAsync(Guid id, GetBranchBoxInstallPackageDto input);

        /// <summary>Kimlik sırrını döndürür; eski sır anında geçersizleşir.</summary>
        Task<BranchBoxSecretDto> RotateCredentialAsync(Guid id);

        /// <summary>Aktive EDİLMEMİŞ kutunun kimliğini iptal eder.</summary>
        Task<BranchBoxDto> RevokeAsync(Guid id, RevokeBranchBoxDto input);

        /// <summary>AKTİF kutunun acil iptali; şube kurtarma bekler hâle gelir.</summary>
        Task<BranchBoxDto> EmergencyRevokeAsync(Guid id, RevokeBranchBoxDto input);

        /// <summary>Kurtarmayı tamamlar; şubenin bulut yazması yeniden açılır.</summary>
        Task<BranchBoxDto> CompleteRecoveryAsync(Guid id, RevokeBranchBoxDto input);

        /// <summary>Şubenin sahipliğini değiştiren operasyonların izi.</summary>
        Task<List<BranchBoxLifecycleAuditLogDto>> GetLifecycleAuditLogsAsync(Guid id);
    }
}
