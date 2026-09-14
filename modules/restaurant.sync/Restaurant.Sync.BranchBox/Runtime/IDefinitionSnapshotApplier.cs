using Restaurant.Sync.Dtos;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.Runtime;

public interface IDefinitionSnapshotApplier
{
    Task<int> ApplyAsync(
        DefinitionSnapshotContentDto snapshot,
        Guid branchBoxId,
        CancellationToken cancellationToken = default);
}
