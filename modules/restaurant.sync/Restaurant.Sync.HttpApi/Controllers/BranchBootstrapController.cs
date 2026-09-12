using Microsoft.AspNetCore.Mvc;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Auditing;

namespace Restaurant.Sync.Controllers
{
    /// <summary>
    /// bkz. REST-319 - başlangıç paketinin bulut uçları.
    ///
    /// <para>
    /// Kutunun çağırdığı uçlar <b>POST</b>'tur, GET değil: istek kutunun kimlik sırrını taşıyor
    /// ve sır bir query string'e konursa sunucu erişim loglarına, ters vekil loglarına ve
    /// tarayıcı geçmişine düz metin olarak yazılır (CatalogSyncController ile aynı gerekçe).
    /// </para>
    /// </summary>
    [RemoteService(Name = SyncRemoteServiceConsts.RemoteServiceName)]
    [Area(SyncRemoteServiceConsts.ModuleName)]
    [Route("api/sync/bootstrap")]
    public class BranchBootstrapController : AbpControllerBase
    {
        private readonly IBranchBootstrapAppService _bootstrapAppService;

        public BranchBootstrapController(IBranchBootstrapAppService bootstrapAppService)
        {
            _bootstrapAppService = bootstrapAppService;
        }

        /* ========================================
         * YÖNETİCİ UÇLARI
         * ======================================== */

        /// <summary>Geçiş önkoşullarının durumu; yalnızca okur, kilit koymaz.</summary>
        [HttpGet("readiness/{boxId}")]
        public Task<BootstrapCutoverReadinessDto> GetCutoverReadinessAsync(Guid boxId)
        {
            return _bootstrapAppService.GetCutoverReadinessAsync(boxId);
        }

        /// <summary>
        /// Paketi üretir. Şube yazmalarını cutover kilidiyle KAPATIR; önkoşullar sağlanmıyorsa
        /// kilit konmadan açık bir iş hatasıyla durur.
        /// </summary>
        [HttpPost("prepare")]
        public Task<BranchBootstrapManifestDto> PrepareAsync([FromBody] PrepareBootstrapPackageDto input)
        {
            return _bootstrapAppService.PrepareAsync(input);
        }

        /// <summary>
        /// bkz. REST-321 - hazırlanmış ama tamamlanmamış geçişten tek işlemle çıkar; şube yeniden
        /// satış yapabilir hâle gelir. Gerekçe zorunludur.
        /// </summary>
        [HttpPost("abort-cutover")]
        public Task AbortCutoverAsync([FromBody] AbortCutoverDto input)
        {
            return _bootstrapAppService.AbortCutoverAsync(input);
        }

        /* ========================================
         * KUTUNUN ÇAĞIRDIĞI UÇ NOKTALAR
         * ======================================== */

        /// <summary>Kutunun indirebileceği güncel paketin manifesti. Kullanıcı oturumu gerektirmez.</summary>
        [HttpPost("manifest")]
        [DisableAuditing]
        public Task<BranchBootstrapManifestDto> GetManifestAsync([FromBody] BootstrapPackageRequestDto input)
        {
            return _bootstrapAppService.GetManifestAsync(input);
        }

        /// <summary>Tek bir chunk'ın içeriği.</summary>
        [HttpPost("chunk")]
        [DisableAuditing]
        public Task<BootstrapChunkDto> GetChunkAsync([FromBody] BootstrapChunkRequestDto input)
        {
            return _bootstrapAppService.GetChunkAsync(input);
        }

        /// <summary>Kutunun "paketi uyguladım" raporu; Ready kapısı.</summary>
        [HttpPost("complete")]
        [DisableAuditing]
        public Task<BootstrapCompletionResultDto> CompleteAsync([FromBody] BootstrapCompletionDto input)
        {
            return _bootstrapAppService.CompleteAsync(input);
        }
    }
}
