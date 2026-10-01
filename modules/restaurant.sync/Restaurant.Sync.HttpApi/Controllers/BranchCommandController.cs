using Microsoft.AspNetCore.Mvc;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Sync.Controllers;

[Area(SyncRemoteServiceConsts.ModuleName)]
[RemoteService(Name = SyncRemoteServiceConsts.RemoteServiceName)]
[Route("api/sync/branch-commands")]
public class BranchCommandController(IBranchCommandAppService service) : AbpControllerBase
{
    [HttpPost]
    public Task<BranchCommandDto> EnqueueAsync([FromBody] EnqueueBranchCommandDto input) =>
        service.EnqueueAsync(input);

    [HttpGet("{id:guid}")]
    public Task<BranchCommandDto> GetAsync(Guid id) => service.GetAsync(id);

    [HttpPost("{id:guid}/cancel")]
    public Task<BranchCommandDto> CancelAsync(Guid id) => service.CancelAsync(id);

    [HttpPost("pull")]
    public Task<BranchCommandEnvelopeDto> PullAsync([FromBody] PullBranchCommandDto input) =>
        service.PullAsync(input);

    [HttpPost("outcomes")]
    public Task ReportOutcomeAsync([FromBody] ReportBranchCommandOutcomeDto input) =>
        service.ReportOutcomeAsync(input);
}
