using Restaurant.Sync.Dtos;
using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Sync.Services
{
    /// <summary>
    /// bkz. REST-322 - geçişin host ucu. Bütün uçlar host-only izinle korunur ve paket
    /// üretimi/aktivasyon geçerli bir kiracı onayı ister.
    /// </summary>
    public interface IHostBranchBootstrapAppService : IApplicationService
    {
        /// <summary>
        /// Geçiş önkoşullarının durumu: açık sipariş, açık kasa oturumu, açık iş günü.
        /// Yalnızca okur, kilit koymaz, onay istemez.
        /// </summary>
        Task<BootstrapCutoverReadinessDto> GetCutoverReadinessAsync(Guid boxId);

        /// <summary>
        /// Paketi üretir ve kiracı onayını ürettiği pakete bağlar. Şube yazmalarını cutover
        /// kilidiyle kapatır; onay yoksa kilit KONMADAN açık bir iş hatasıyla durur.
        /// </summary>
        Task<BranchBootstrapManifestDto> PrepareAsync(PrepareBootstrapPackageDto input);

        /// <summary>
        /// Şubenin yazma otoritesini kutuya devreder ve kiracı onayını tüketir; ikisi aynı iş
        /// biriminde. Tüketilen onay bir daha kullanılamaz.
        /// </summary>
        Task ActivateAsync(ActivateBranchBoxDto input);

        /// <summary>bkz. REST-321 - yarıda kalan geçişten çıkış, host tarafı.</summary>
        Task AbortCutoverAsync(AbortCutoverDto input);
    }
}
