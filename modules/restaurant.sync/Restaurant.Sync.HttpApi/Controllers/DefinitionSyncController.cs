using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Sync.Controllers;

[RemoteService(Name = SyncRemoteServiceConsts.RemoteServiceName)]
[Area(SyncRemoteServiceConsts.ModuleName)]
[Route("api/sync/definitions")]
public class DefinitionSyncController : AbpControllerBase
{
    private readonly IDefinitionSyncAppService _service;

    public DefinitionSyncController(IDefinitionSyncAppService service)
    {
        _service = service;
    }

    [HttpPost]
    [AllowAnonymous]
    public Task<DefinitionSyncBatchDto> GetDefinitionsAsync([FromBody] DefinitionSyncRequestDto input) =>
        _service.GetDefinitionsAsync(input);
}
