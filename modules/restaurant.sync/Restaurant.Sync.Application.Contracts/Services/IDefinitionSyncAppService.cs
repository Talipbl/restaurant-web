using Restaurant.Sync.Dtos;
using System.Threading.Tasks;

namespace Restaurant.Sync.Services;

public interface IDefinitionSyncAppService
{
    Task<DefinitionSyncBatchDto> GetDefinitionsAsync(DefinitionSyncRequestDto input);
}
