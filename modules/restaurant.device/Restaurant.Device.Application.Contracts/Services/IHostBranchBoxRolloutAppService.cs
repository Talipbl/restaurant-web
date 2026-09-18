using Restaurant.Devices.Dtos;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// bkz. REST-331 - filo sürümleri (host). Paket yüklenirken imza, payload hash'i ve manifest
    /// bulutta doğrulanır; doğrulanmayan paket kayda girmez.
    /// </summary>
    public interface IHostBranchBoxReleaseAppService : IApplicationService
    {
        Task<List<BranchBoxReleaseDto>> GetListAsync();

        Task<BranchBoxReleaseDto> GetAsync(Guid id);

        Task<BranchBoxReleaseDto> UploadAsync(UploadBranchBoxReleaseDto input);

        Task<BranchBoxReleaseDto> WithdrawAsync(Guid id, BranchBoxRolloutReasonDto input);

        Task<BranchBoxReleaseDto> SetSecurityRequiredAsync(Guid id, SetBranchBoxReleaseSecurityDto input);
    }

    /// <summary>bkz. REST-331 - rollout planları, kutu hedefleri ve denetim izi (host).</summary>
    public interface IHostBranchBoxRolloutAppService : IApplicationService
    {
        Task<List<BranchBoxRolloutPlanDto>> GetListAsync();

        Task<BranchBoxRolloutPlanDto> GetAsync(Guid id);

        Task<BranchBoxRolloutPlanDto> CreateAsync(CreateBranchBoxRolloutPlanDto input);

        Task<BranchBoxRolloutPlanDto> StartAsync(Guid id);

        Task<BranchBoxRolloutPlanDto> AdvanceAsync(Guid id);

        Task<BranchBoxRolloutPlanDto> PauseAsync(Guid id, PauseBranchBoxRolloutDto input);

        Task<BranchBoxRolloutPlanDto> ResumeAsync(Guid id, BranchBoxRolloutReasonDto input);

        Task<BranchBoxRolloutPlanDto> CancelAsync(Guid id, BranchBoxRolloutReasonDto input);

        Task<PagedResultDto<BranchBoxDesiredStateDto>> GetAssignmentsAsync(Guid id, GetBranchBoxRolloutAssignmentsDto input);

        Task<BranchBoxDesiredStateDto?> GetBoxDesiredStateAsync(Guid branchBoxId);

        Task<BranchBoxDesiredStateDto> AssignToBoxAsync(Guid branchBoxId, AssignBranchBoxReleaseDto input);

        Task ClearBoxAssignmentAsync(Guid branchBoxId, BranchBoxRolloutReasonDto input);

        Task SetBoxRingAsync(Guid branchBoxId, SetBranchBoxRingDto input);

        Task<PagedResultDto<BranchBoxRolloutAuditLogDto>> GetAuditLogsAsync(GetBranchBoxRolloutAuditLogsDto input);

        /// <summary>bkz. REST-331 Faz 5 - asgari güvenli sürümün altındaki kutular ve durumları.</summary>
        Task<BranchBoxRolloutComplianceDto> GetComplianceAsync();
    }
}
