using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Auditing;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Controllers;

/// <summary>
/// Kutunun olay ucu. Kimlik doğrulaması kullanıcı oturumuyla değil, gövdedeki kutu kimlik bilgisiyle
/// yapılır (komut ucuyla aynı kural).
/// </summary>
[RemoteService(Name = SyncRemoteServiceConsts.RemoteServiceName)]
[Area(SyncRemoteServiceConsts.ModuleName)]
[Route("api/sync/events")]
[AllowAnonymous]
[DisableAuditing]
public class SyncEventController(ISyncEventAppService service) : AbpControllerBase
{
    [HttpPost]
    [UnitOfWork(IsDisabled = true)]
    [RequestSizeLimit(1048576)]
    public Task<SubmitSyncEventResultDto> SubmitAsync([FromBody] SubmitSyncEventDto input)
        => service.SubmitAsync(input);
}
