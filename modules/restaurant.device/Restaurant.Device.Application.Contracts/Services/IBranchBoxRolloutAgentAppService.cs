using Restaurant.Devices.Dtos;
using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;
using Volo.Abp.Content;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// bkz. REST-331 Faz 2 - KUTUNUN çağırdığı rollout uçları. Çağıran kullanıcı değil makinedir
    /// ve kimlik sırrıyla tanınır (heartbeat ile aynı sözleşme); bulut kutuya bir şey İTMEZ.
    /// </summary>
    public interface IBranchBoxRolloutAgentAppService : IApplicationService
    {
        Task<BranchBoxDesiredStateResponseDto> GetDesiredStateAsync(BranchBoxDesiredStateRequestDto input);

        Task<BranchBoxSoftwareUpdateReportResultDto> ReportAsync(BranchBoxSoftwareUpdateReportDto input);

        /// <summary>
        /// Paketi yalnız kutunun GÜNCEL hedefi o sürümse verir; aksi hâlde <c>null</c> (404).
        /// Kutu, atanmamış bir sürümü indirip kuramaz.
        /// </summary>
        Task<IRemoteStreamContent?> GetPackageAsync(Guid boxId, string credential, Guid releaseId);
    }
}
