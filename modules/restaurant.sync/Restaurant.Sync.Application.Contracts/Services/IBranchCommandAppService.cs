using Restaurant.Sync.Dtos;
using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Restaurant.Sync.Services;

public interface IBranchCommandAppService : IApplicationService
{
    Task<BranchCommandDto> EnqueueAsync(EnqueueBranchCommandDto input);
    Task<BranchCommandDto> GetAsync(Guid id);
    Task<BranchCommandDto> CancelAsync(Guid id);
    Task<BranchCommandEnvelopeDto> PullAsync(PullBranchCommandDto input);
    Task ReportOutcomeAsync(ReportBranchCommandOutcomeDto input);
}
