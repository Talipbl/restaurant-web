using Restaurant.Sync.Dtos;
using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Sync.Services
{
    /// <summary>
    /// bkz. REST-319 - başlangıç paketinin bulut ucu.
    ///
    /// İki farklı çağıran vardır ve yetkilendirmeleri farklıdır:
    /// <list type="bullet">
    /// <item><b>Kiracı yöneticisi:</b> yalnız yarıda kalan geçişi iptal eder. bkz. REST-322 -
    /// hazırlık sorgusu, paket üretimi ve aktivasyon host tarafına taşındı
    /// (<see cref="IHostBranchBootstrapAppService"/>): kurulumu yapan ve arızayı çözen taraf
    /// host'tur. Kiracının geçişe katkısı ONAY vermektir
    /// (<see cref="ICutoverAuthorizationAppService"/>).</item>
    /// <item><b>Kutunun kendisi</b> (makine): manifesti ve chunk'ları indirir. Kullanıcı oturumu
    /// yoktur; kutu kendini kimlik sırrıyla tanıtır ve <c>Connectable</c> seviyesi yeter —
    /// paketi indirdiği sırada tanım gereği henüz <c>Active</c> DEĞİLDİR.</item>
    /// </list>
    /// </summary>
    public interface IBranchBootstrapAppService : IApplicationService
    {
        /// <summary>
        /// bkz. REST-321 - hazırlanmış ama tamamlanmamış geçişten tek işlemle çıkar: cutover
        /// kilidini kaldırır, paketi iptal eder ve şube yeniden satış yapabilir hâle gelir.
        /// Gerekçe zorunludur; host da kiracı da çağırabilir.
        /// </summary>
        Task AbortCutoverAsync(AbortCutoverDto input);

        /// <summary>Kutunun indirebileceği güncel paketin manifesti.</summary>
        Task<BranchBootstrapManifestDto> GetManifestAsync(BootstrapPackageRequestDto input);

        /// <summary>Tek bir chunk'ın içeriği.</summary>
        Task<BootstrapChunkDto> GetChunkAsync(BootstrapChunkRequestDto input);

        /// <summary>
        /// Ready kapısı: kutunun uyguladıklarını manifest ve kapsam kayıt defteriyle karşılaştırır;
        /// geçerse kutu <c>Ready</c>, geçmezse <c>Failed</c> olur.
        /// </summary>
        Task<BootstrapCompletionResultDto> CompleteAsync(BootstrapCompletionDto input);
    }
}
