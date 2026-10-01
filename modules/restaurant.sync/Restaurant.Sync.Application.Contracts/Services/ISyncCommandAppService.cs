using System.Threading.Tasks;
using Restaurant.Sync.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Sync.Services;

public interface ISyncCommandAppService : IApplicationService
{
    Task<SubmitSyncCommandResultDto> SubmitAsync(SubmitSyncCommandDto input);
}
