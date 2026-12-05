using Restaurant.Sync.Dtos;
using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Sync.Services
{
    /// <summary>
    /// Geçişin host ucu. Bütün uçlar host-only izinle korunur; Geçişi başlat geçerli bir kiracı
    /// onayı ister.
    /// </summary>
    public interface IHostBranchBootstrapAppService : IApplicationService
    {
        /// <summary>
        /// Hazırlık kartı: engeller (açık sipariş, açık kasa oturumu, açık iş günü, kutu durumu,
        /// satışa açık ürün yok) ve stok uyarısı. Yalnızca okur, kilit koymaz, onay istemez.
        /// </summary>
        Task<BootstrapCutoverReadinessDto> GetCutoverReadinessAsync(Guid boxId);

        /// <summary>
        /// Geçişi başlat: hazırlık kartında engel varsa durur; kutu <c>Enrolled</c>/<c>Failed</c>
        /// ise paketi hazırlar ve şubeyi kilitler, <c>Ready</c> ise aktivasyonu yeniden dener ve
        /// kiracı onayını tüketir. Onay yoksa ya da süresi dolmuşsa kilit KONMADAN durur.
        /// </summary>
        Task<StartCutoverResultDto> StartCutoverAsync(StartCutoverDto input);

        /// <summary>Yarıda kalan geçişten çıkış, host tarafı.</summary>
        Task AbortCutoverAsync(AbortCutoverDto input);
    }
}
