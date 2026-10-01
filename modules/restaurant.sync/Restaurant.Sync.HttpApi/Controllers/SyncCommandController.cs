using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Auditing;
using Volo.Abp.Uow;
using Volo.Abp;

namespace Restaurant.Sync.Controllers;

[RemoteService(Name = SyncRemoteServiceConsts.RemoteServiceName)]
[Area(SyncRemoteServiceConsts.ModuleName)]
[Route("api/sync/commands")]
[AllowAnonymous]
[DisableAuditing]
public class SyncCommandController(ISyncCommandAppService service) : AbpControllerBase
{
    [HttpPost]
    [UnitOfWork(IsDisabled = true)]
    [RequestSizeLimit(1048576)]
    public Task<SubmitSyncCommandResultDto> SubmitAsync([FromBody] SubmitSyncCommandDto input)
        => service.SubmitAsync(input);
}
