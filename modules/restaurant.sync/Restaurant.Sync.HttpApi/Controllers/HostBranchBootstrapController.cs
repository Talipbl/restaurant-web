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
    /// Geçişin <b>host</b> uçları: hazırlık durumu, Geçişi başlat ve geçişi iptal.
    ///
    /// <para>
    /// Önek bilinçli olarak <c>api/host/...</c>: kutunun LAN'a açtığı API beyaz listesi önek
    /// eşlemesiyle çalıştığından (<c>ApiAllowListMiddleware</c>), host yürütmesinin kutuda
    /// açılması önek düzeyinde imkânsız olur.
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
        /// Geçişi başlat: kutunun durumuna göre paketi hazırlar (şubeyi kilitler) ya da
        /// aktivasyonu yeniden dener. Engel, onay yokluğu ya da süresi dolmuş onay kilit
        /// konmadan açık bir iş hatasıyla durur.
        /// </summary>
        [HttpPost("start-cutover")]
        public Task<StartCutoverResultDto> StartCutoverAsync([FromBody] StartCutoverDto input)
        {
            return _hostBootstrapAppService.StartCutoverAsync(input);
        }

        /// <summary>Yarıda kalan geçişten çıkış, host tarafı. Gerekçe zorunludur.</summary>
        [HttpPost("abort-cutover")]
        public Task AbortCutoverAsync([FromBody] AbortCutoverDto input)
        {
            return _hostBootstrapAppService.AbortCutoverAsync(input);
        }
    }
}
