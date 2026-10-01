using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Rollout;
using Restaurant.Devices.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Devices.Controllers
{
    /// <summary>
    /// bkz. REST-331 - filo sürümleri. Önek <c>api/host/...</c>: rollout yönetimi şube LAN'ına
    /// açılacak bir yüzey değildir ve kutunun önek bazlı beyaz listesi bu önekin hiçbir yolunu
    /// geçirmez (bkz. <see cref="HostBranchBoxController"/>).
    /// </summary>
    [Area(DevicesRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = DevicesRemoteServiceConsts.RemoteServiceName)]
    [Route("api/host/devices/branch-box-releases")]
    public class HostBranchBoxReleaseController : AbpControllerBase
    {
        private readonly IHostBranchBoxReleaseAppService _releaseAppService;

        public HostBranchBoxReleaseController(IHostBranchBoxReleaseAppService releaseAppService)
        {
            _releaseAppService = releaseAppService;
        }

        [HttpGet]
        public Task<List<BranchBoxReleaseDto>> GetListAsync()
        {
            return _releaseAppService.GetListAsync();
        }

        [HttpGet("{id}")]
        public Task<BranchBoxReleaseDto> GetAsync(Guid id)
        {
            return _releaseAppService.GetAsync(id);
        }

        /// <summary>
        /// Paket yükleme (multipart). Varsayılan Kestrel/form sınırları (~30 MB / 128 MB) self-contained
        /// paketi keser; sınır burada paketin tavanına çekilir. Tavanın asıl uygulayıcısı yine
        /// okuyucudur (<c>BranchBoxReleasePackageReader</c>).
        /// </summary>
        [HttpPost]
        [RequestSizeLimit(BranchBoxRolloutConsts.MaxPackageBytes + 1024 * 1024)]
        [RequestFormLimits(MultipartBodyLengthLimit = BranchBoxRolloutConsts.MaxPackageBytes + 1024 * 1024)]
        [Consumes("multipart/form-data")]
        public Task<BranchBoxReleaseDto> UploadAsync([FromForm] UploadBranchBoxReleaseDto input)
        {
            return _releaseAppService.UploadAsync(input);
        }

        [HttpPost("{id}/withdraw")]
        public Task<BranchBoxReleaseDto> WithdrawAsync(Guid id, [FromBody] BranchBoxRolloutReasonDto input)
        {
            return _releaseAppService.WithdrawAsync(id, input);
        }

        [HttpPut("{id}/security-required")]
        public Task<BranchBoxReleaseDto> SetSecurityRequiredAsync(Guid id, [FromBody] SetBranchBoxReleaseSecurityDto input)
        {
            return _releaseAppService.SetSecurityRequiredAsync(id, input);
        }
    }

    /// <summary>bkz. REST-331 - rollout planları ve denetim izi (host).</summary>
    [Area(DevicesRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = DevicesRemoteServiceConsts.RemoteServiceName)]
    [Route("api/host/devices/branch-box-rollouts")]
    public class HostBranchBoxRolloutController : AbpControllerBase
    {
        private readonly IHostBranchBoxRolloutAppService _rolloutAppService;

        public HostBranchBoxRolloutController(IHostBranchBoxRolloutAppService rolloutAppService)
        {
            _rolloutAppService = rolloutAppService;
        }

        [HttpGet]
        public Task<List<BranchBoxRolloutPlanDto>> GetListAsync()
        {
            return _rolloutAppService.GetListAsync();
        }

        [HttpGet("{id}")]
        public Task<BranchBoxRolloutPlanDto> GetAsync(Guid id)
        {
            return _rolloutAppService.GetAsync(id);
        }

        [HttpPost]
        public Task<BranchBoxRolloutPlanDto> CreateAsync([FromBody] CreateBranchBoxRolloutPlanDto input)
        {
            return _rolloutAppService.CreateAsync(input);
        }

        [HttpPost("{id}/start")]
        public Task<BranchBoxRolloutPlanDto> StartAsync(Guid id)
        {
            return _rolloutAppService.StartAsync(id);
        }

        [HttpPost("{id}/advance")]
        public Task<BranchBoxRolloutPlanDto> AdvanceAsync(Guid id)
        {
            return _rolloutAppService.AdvanceAsync(id);
        }

        [HttpPost("{id}/pause")]
        public Task<BranchBoxRolloutPlanDto> PauseAsync(Guid id, [FromBody] PauseBranchBoxRolloutDto input)
        {
            return _rolloutAppService.PauseAsync(id, input);
        }

        [HttpPost("{id}/resume")]
        public Task<BranchBoxRolloutPlanDto> ResumeAsync(Guid id, [FromBody] BranchBoxRolloutReasonDto input)
        {
            return _rolloutAppService.ResumeAsync(id, input);
        }

        [HttpPost("{id}/cancel")]
        public Task<BranchBoxRolloutPlanDto> CancelAsync(Guid id, [FromBody] BranchBoxRolloutReasonDto input)
        {
            return _rolloutAppService.CancelAsync(id, input);
        }

        [HttpGet("{id}/assignments")]
        public Task<PagedResultDto<BranchBoxDesiredStateDto>> GetAssignmentsAsync(
            Guid id,
            [FromQuery] GetBranchBoxRolloutAssignmentsDto input)
        {
            return _rolloutAppService.GetAssignmentsAsync(id, input);
        }

        /// <summary>bkz. REST-331 Faz 5 - asgari güvenli sürümün altındaki kutular.</summary>
        [HttpGet("compliance")]
        public Task<BranchBoxRolloutComplianceDto> GetComplianceAsync()
        {
            return _rolloutAppService.GetComplianceAsync();
        }

        [HttpGet("audit-logs")]
        public Task<PagedResultDto<BranchBoxRolloutAuditLogDto>> GetAuditLogsAsync(
            [FromQuery] GetBranchBoxRolloutAuditLogsDto input)
        {
            return _rolloutAppService.GetAuditLogsAsync(input);
        }
    }

    /// <summary>bkz. REST-331 - tek kutunun yazılım hedefi ve halkası (host).</summary>
    [Area(DevicesRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = DevicesRemoteServiceConsts.RemoteServiceName)]
    [Route("api/host/devices/branch-boxes")]
    public class HostBranchBoxDesiredStateController : AbpControllerBase
    {
        private readonly IHostBranchBoxRolloutAppService _rolloutAppService;

        public HostBranchBoxDesiredStateController(IHostBranchBoxRolloutAppService rolloutAppService)
        {
            _rolloutAppService = rolloutAppService;
        }

        [HttpGet("{id}/desired-state")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public Task<BranchBoxDesiredStateDto?> GetDesiredStateAsync(Guid id)
        {
            return _rolloutAppService.GetBoxDesiredStateAsync(id);
        }

        [HttpPut("{id}/desired-state")]
        public Task<BranchBoxDesiredStateDto> AssignAsync(Guid id, [FromBody] AssignBranchBoxReleaseDto input)
        {
            return _rolloutAppService.AssignToBoxAsync(id, input);
        }

        [HttpPost("{id}/desired-state/clear")]
        public Task ClearAsync(Guid id, [FromBody] BranchBoxRolloutReasonDto input)
        {
            return _rolloutAppService.ClearBoxAssignmentAsync(id, input);
        }

        [HttpPut("{id}/ring")]
        public Task SetRingAsync(Guid id, [FromBody] SetBranchBoxRingDto input)
        {
            return _rolloutAppService.SetBoxRingAsync(id, input);
        }
    }
}
