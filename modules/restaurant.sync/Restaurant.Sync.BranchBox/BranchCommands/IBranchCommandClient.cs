using Restaurant.Sync.Dtos;
using System.Threading;
using System.Threading.Tasks;

namespace Restaurant.Sync.BranchCommands;

public interface IBranchCommandClient
{
    Task<BranchCommandEnvelopeDto> PullAsync(CancellationToken cancellationToken = default);
    Task ReportAsync(ReportBranchCommandOutcomeDto input, CancellationToken cancellationToken = default);
}

