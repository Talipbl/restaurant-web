using Restaurant.Devices.Dtos;
using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Devices.Services
{
    /// <summary>
    /// Kiracının kendi kutularının kanal sağlığı. Yalnız OKUMA; görünüm her kiracıda açıktır.
    /// </summary>
    public interface IBranchBoxChannelHealthAppService : IApplicationService
    {
        Task<BranchBoxChannelHealthListResultDto> GetListAsync(GetBranchBoxChannelHealthListDto input);

        Task<PagedResultDto<BranchBoxChannelHealthHistoryDto>> GetHistoryAsync(
            Guid branchBoxId, GetBranchBoxChannelHealthHistoryDto input);
    }

    /// <summary>
    /// Bütün kiracıların kutularının kanal sağlığı (host). Görünüm bayrağından
    /// bağımsızdır: backfill'i yürütüp kiracıda bayrağı açmadan önce gözlemleyen taraf host'tur.
    /// </summary>
    public interface IHostBranchBoxChannelHealthAppService : IApplicationService
    {
        Task<BranchBoxChannelHealthListResultDto> GetListAsync(GetHostBranchBoxChannelHealthListDto input);

        Task<PagedResultDto<BranchBoxChannelHealthHistoryDto>> GetHistoryAsync(
            Guid branchBoxId, GetBranchBoxChannelHealthHistoryDto input);
    }
}
