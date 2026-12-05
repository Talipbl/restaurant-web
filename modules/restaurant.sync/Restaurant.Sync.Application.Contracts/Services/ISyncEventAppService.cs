using System.Threading.Tasks;
using Restaurant.Sync.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Sync.Services;

/// <summary>Kutudan gelen aggregate durumunu alır ve bulut tablolarına yansıtır.</summary>
public interface ISyncEventAppService : IApplicationService
{
    Task<SubmitSyncEventResultDto> SubmitAsync(SubmitSyncEventDto input);
}
