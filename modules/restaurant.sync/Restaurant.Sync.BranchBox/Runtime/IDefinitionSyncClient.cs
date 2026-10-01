using Restaurant.Sync.Dtos;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Runtime;

public interface IDefinitionSyncClient
{
    Task<DefinitionSyncBatchDto> FetchAsync(
        string? knownHash,
        string? expectedHash,
        int batchIndex,
        CancellationToken cancellationToken = default);
}
