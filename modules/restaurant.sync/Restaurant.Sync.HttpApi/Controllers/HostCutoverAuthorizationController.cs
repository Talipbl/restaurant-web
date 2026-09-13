using Microsoft.AspNetCore.Mvc;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Sync.Controllers
{
    /// <summary>
    /// Host'un kiracı onayını salt-okunur incelediği uçlar. Host onay veremez veya onayı
    /// geri alamaz; bu işlemler kiracı yüzeyinde kalır.
    /// </summary>
    [RemoteService(Name = SyncRemoteServiceConsts.RemoteServiceName)]
    [Area(SyncRemoteServiceConsts.ModuleName)]
    [Route("api/host/sync/cutover-authorizations")]
    public class HostCutoverAuthorizationController : AbpControllerBase
    {
        private readonly IHostCutoverAuthorizationAppService _hostAuthorizationAppService;

        public HostCutoverAuthorizationController(
            IHostCutoverAuthorizationAppService hostAuthorizationAppService)
        {
            _hostAuthorizationAppService = hostAuthorizationAppService;
        }

        /// <summary>Kutunun açık kiracı onayı; yoksa null.</summary>
        [HttpGet("by-box/{boxId}/open")]
        public Task<CutoverAuthorizationDto?> GetOpenForBoxAsync(Guid boxId)
        {
            return _hostAuthorizationAppService.GetOpenForBoxAsync(boxId);
        }
    }
}
