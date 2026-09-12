using Restaurant.Devices.Dtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// bkz. REST-281 - şube kutusu kayıt defteri.
    ///
    /// İki farklı çağıran vardır ve yetkilendirmeleri de farklıdır:
    /// <list type="bullet">
    /// <item><b>Yönetici</b> (bulut kullanıcısı): kutu oluşturur, provizyon token'ı üretir,
    /// sır döndürür, iptal eder. ABP izinleriyle korunur.</item>
    /// <item><b>Kutunun kendisi</b> (makine): <see cref="EnrollAsync"/> ve
    /// <see cref="HeartbeatAsync"/> çağırır. Kullanıcı oturumu yoktur; kutu kendini kimlik
    /// sırrıyla tanıtır, bu yüzden bu iki uç nokta izinle DEĞİL sırla korunur.</item>
    /// </list>
    /// </summary>
    public interface IBranchBoxAppService : IApplicationService
    {
        Task<List<BranchBoxDto>> GetListAsync();

        Task<BranchBoxDto> GetAsync(Guid id);

        Task<BranchBoxDto> CreateAsync(CreateBranchBoxDto input);

        Task<BranchBoxDto> UpdateAsync(Guid id, UpdateBranchBoxDto input);

        /// <summary>Tek kullanımlık provizyon token'ı üretir. Düz metin yalnızca burada döner.</summary>
        Task<BranchBoxSecretDto> IssueEnrollmentTokenAsync(Guid id);

        /// <summary>Kimlik sırrını döndürür; eski sır anında geçersizleşir.</summary>
        Task<BranchBoxSecretDto> RotateCredentialAsync(Guid id);

        /// <summary>Kutunun kimliğini iptal eder. Kutu tarafındaki karşılığı: açık vardiyayı tamamla, sonra kilitlen.</summary>
        Task<BranchBoxDto> RevokeAsync(Guid id, RevokeBranchBoxDto input);

        /// <summary>
        /// bkz. REST-319 - şubenin yazma otoritesini kutuya devreder. Yalnız başlangıç aktarımı
        /// tamamlanıp doğrulanmış (<c>Ready</c>) bir kutu aktive edilebilir; enrollment tek
        /// başına yetmez.
        /// </summary>
        Task<BranchBoxDto> ActivateAsync(Guid id);

        /// <summary>
        /// bkz. REST-321 - AKTİF kutunun kimliğini acil yoldan iptal eder ve şubeyi kurtarma
        /// bekler hâle getirir. Bu tek başına şubeyi DURDURMAZ: kutu açık iş gününü kapatana
        /// kadar satmaya devam edebilir ve askıdaki satışları buluta kabul edilir.
        /// </summary>
        Task<BranchBoxDto> EmergencyRevokeAsync(Guid id, RevokeBranchBoxDto input);

        /// <summary>
        /// bkz. REST-321 - kurtarmayı tamamlar; şubenin bulut yazması yeniden açılır ve yeni bir
        /// kutu aktive edilebilir hâle gelir. Gerekçe zorunludur.
        /// </summary>
        Task<BranchBoxDto> CompleteRecoveryAsync(Guid id, RevokeBranchBoxDto input);

        /// <summary>
        /// bkz. REST-321 - şubenin sahipliğini değiştiren operasyonların izi;
        /// <b>reddedilen denemeler dâhil</b>. Yeniden eskiye sıralı.
        /// </summary>
        Task<List<BranchBoxLifecycleAuditLogDto>> GetLifecycleAuditLogsAsync(Guid id);

        /* ========================================
         * KUTUNUN ÇAĞIRDIĞI UÇ NOKTALAR
         * ======================================== */

        /// <summary>Kutu, elindeki provizyon token'ıyla kalıcı kimlik sırrını alır.</summary>
        Task<EnrollBranchBoxResultDto> EnrollAsync(EnrollBranchBoxDto input);

        /// <summary>Kutunun sağlık bildirimi. Komut taşımaz; yalnızca durum taşır.</summary>
        Task<BranchBoxHeartbeatResultDto> HeartbeatAsync(BranchBoxHeartbeatDto input);
    }
}
