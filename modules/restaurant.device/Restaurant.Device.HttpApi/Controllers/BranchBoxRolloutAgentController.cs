using Microsoft.AspNetCore.Mvc;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Rollout;
using Restaurant.Devices.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Auditing;

namespace Restaurant.Devices.Controllers
{
    /// <summary>
    /// bkz. REST-331 Faz 2 - kutunun çağırdığı rollout uçları (heartbeat'le aynı önek ve kimlik
    /// modeli). Bulut kutuya komut itmez; kutu hedefini çeker, paketi indirir, sonucu bildirir.
    /// </summary>
    [Area(DevicesRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = DevicesRemoteServiceConsts.RemoteServiceName)]
    [Route("api/devices/branch-boxes")]
    public class BranchBoxRolloutAgentController : AbpControllerBase
    {
        private readonly IBranchBoxRolloutAgentAppService _agentAppService;

        public BranchBoxRolloutAgentController(IBranchBoxRolloutAgentAppService agentAppService)
        {
            _agentAppService = agentAppService;
        }

        [HttpPost("desired-state")]
        [DisableAuditing]
        public Task<BranchBoxDesiredStateResponseDto> GetDesiredStateAsync([FromBody] BranchBoxDesiredStateRequestDto input)
        {
            return _agentAppService.GetDesiredStateAsync(input);
        }

        [HttpPost("desired-state/report")]
        [DisableAuditing]
        public Task<BranchBoxSoftwareUpdateReportResultDto> ReportAsync([FromBody] BranchBoxSoftwareUpdateReportDto input)
        {
            return _agentAppService.ReportAsync(input);
        }

        /// <summary>
        /// Paket indirme. GET olmasının sebebi aralık isteği (<c>Range</c>): kesilen indirme
        /// baştan başlamaz — şube hattında yüzlerce MB'lık paketi her kesintide yeniden indirmek
        /// güncellemeyi fiilen imkânsız kılardı. Sır başlıkta taşınır; URL'ye (ve dolayısıyla
        /// vekil/erişim günlüklerine) girmez.
        /// </summary>
        [HttpGet("{boxId}/releases/{releaseId}/package")]
        [DisableAuditing]
        public async Task<IActionResult> GetPackageAsync(
            Guid boxId,
            Guid releaseId,
            [FromHeader(Name = BranchBoxRolloutConsts.CredentialHeaderName)] string? credential)
        {
            if (string.IsNullOrWhiteSpace(credential))
            {
                return NotFound();
            }

            var content = await _agentAppService.GetPackageAsync(boxId, credential, releaseId);
            if (content == null)
            {
                // Tanınmayan kutu, atanmamış sürüm ve kapalı kanal AYNI cevabı alır: hangisi
                // olduğunu söylemek sır denemesi yapan birine geri bildirim olurdu.
                return NotFound();
            }

            return File(content.GetStream(), content.ContentType, content.FileName, enableRangeProcessing: true);
        }
    }
}
