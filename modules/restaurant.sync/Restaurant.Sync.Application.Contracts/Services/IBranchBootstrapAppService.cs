using Restaurant.Sync.Dtos;
using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Sync.Services
{
    /// <summary>
    /// Başlangıç paketinin bulut ucu. İki çağıranın yetkilendirmesi farklıdır:
    /// <list type="bullet">
    /// <item><b>Kiracı yöneticisi:</b> hazırlık kartını okur ve yarıda kalan geçişi iptal eder.
    /// Geçişi başlatmak host'tadır (<see cref="IHostBranchBootstrapAppService"/>); kiracının
    /// katkısı ONAY vermektir (<see cref="ICutoverAuthorizationAppService"/>).</item>
    /// <item><b>Kutunun kendisi</b> (makine): manifesti ve chunk'ları indirir. Kullanıcı oturumu
    /// yoktur; kutu kendini kimlik sırrıyla tanıtır ve <c>Connectable</c> seviyesi yeter —
    /// paketi indirdiği sırada tanım gereği henüz <c>Active</c> DEĞİLDİR.</item>
    /// </list>
    /// </summary>
    public interface IBranchBootstrapAppService : IApplicationService
    {
        /// <summary>
        /// Hazırlık kartı: geçişi durduran engeller ve stok uyarısı. Yalnız erişilebilen şubenin
        /// kutusu için okunur.
        /// </summary>
        Task<BootstrapCutoverReadinessDto> GetCutoverReadinessAsync(Guid boxId);

        /// <summary>
        /// Hazırlanmış ama tamamlanmamış geçişten tek işlemle çıkar: cutover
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
        /// geçerse kutu <c>Ready</c>, geçmezse <c>Failed</c> olur. <c>Ready</c> olan kutu, pakete bağlı
        /// ve geri alınmamış kiracı onayı varsa kendiliğinden aktive edilir; aktivasyon düşerse kutu
        /// <c>Ready</c> kalır, sebep kutu kaydına yazılır ve rapor yine kabul edilir.
        /// </summary>
        Task<BootstrapCompletionResultDto> CompleteAsync(BootstrapCompletionDto input);
    }
}
