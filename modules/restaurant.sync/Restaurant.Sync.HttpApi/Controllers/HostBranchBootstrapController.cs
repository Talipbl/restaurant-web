using Microsoft.AspNetCore.Mvc;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Sync.Controllers
{
    /// <summary>
    /// bkz. REST-322 - geçişin <b>host</b> uçları: hazırlık durumu, paket üretimi, aktivasyon
    /// ve geçişi iptal.
    ///
    /// <para>
    /// Önek bilinçli olarak <c>api/host/...</c>: kutunun LAN'a açtığı API beyaz listesi önek
    /// eşlemesiyle çalıştığından (<c>ApiAllowListMiddleware</c>), host yürütmesinin kutuda
    /// açılması önek düzeyinde imkânsız olur (kabul kriteri 9).
    /// </para>
    /// </summary>
    [RemoteService(Name = SyncRemoteServiceConsts.RemoteServiceName)]
    [Area(SyncRemoteServiceConsts.ModuleName)]
    [Route("api/host/sync/bootstrap")]
    public class HostBranchBootstrapController : AbpControllerBase
    {
        private readonly IHostBranchBootstrapAppService _hostBootstrapAppService;

        public HostBranchBootstrapController(IHostBranchBootstrapAppService hostBootstrapAppService)
        {
            _hostBootstrapAppService = hostBootstrapAppService;
        }

        /// <summary>Geçiş önkoşullarının durumu; yalnızca okur, kilit koymaz, onay istemez.</summary>
        [HttpGet("readiness/{boxId}")]
        public Task<BootstrapCutoverReadinessDto> GetCutoverReadinessAsync(Guid boxId)
        {
            return _hostBootstrapAppService.GetCutoverReadinessAsync(boxId);
        }

        /// <summary>
        /// Paketi üretir ve kiracı onayını ürettiği pakete bağlar. Şube yazmalarını cutover
        /// kilidiyle KAPATIR; onay yoksa ya da önkoşullar sağlanmıyorsa kilit konmadan açık bir
        /// iş hatasıyla durur.
        /// </summary>
        [HttpPost("prepare")]
        public Task<BranchBootstrapManifestDto> PrepareAsync([FromBody] PrepareBootstrapPackageDto input)
        {
            return _hostBootstrapAppService.PrepareAsync(input);
        }

        /// <summary>
        /// Şubenin yazma otoritesini kutuya devreder ve kiracı onayını tüketir; ikisi aynı iş
        /// biriminde. Tüketilen onay bir daha kullanılamaz.
        /// </summary>
        [HttpPost("activate")]
        public Task ActivateAsync([FromBody] ActivateBranchBoxDto input)
        {
            return _hostBootstrapAppService.ActivateAsync(input);
        }

        /// <summary>bkz. REST-321 - yarıda kalan geçişten çıkış, host tarafı. Gerekçe zorunludur.</summary>
        [HttpPost("abort-cutover")]
        public Task AbortCutoverAsync([FromBody] AbortCutoverDto input)
        {
            return _hostBootstrapAppService.AbortCutoverAsync(input);
        }
    }
}
