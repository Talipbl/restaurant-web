using Microsoft.AspNetCore.Mvc;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Services;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Sync.Controllers
{
    /// <summary>
    /// bkz. REST-322 - cutover onayının <b>kiracı</b> uçları.
    ///
    /// <para>
    /// Kiracı önekindedir (<c>api/sync/...</c>) ama kutunun beyaz listesinde YOKTUR: onay bulut
    /// portalından verilir, kutunun LAN'ından değil. Kutunun kendi ekranından şubenin yazmaya
    /// kapanmasına izin verilebilmesi, geçişi onaylayan ile yürüten tarafın ayrımını anlamsız
    /// kılardı.
    /// </para>
    /// </summary>
    [RemoteService(Name = SyncRemoteServiceConsts.RemoteServiceName)]
    [Area(SyncRemoteServiceConsts.ModuleName)]
    [Route("api/sync/cutover-authorizations")]
    public class CutoverAuthorizationController : AbpControllerBase
    {
        private readonly ICutoverAuthorizationAppService _authorizationAppService;

        public CutoverAuthorizationController(ICutoverAuthorizationAppService authorizationAppService)
        {
            _authorizationAppService = authorizationAppService;
        }

        /// <summary>Şubesi için geçiş onayı verir.</summary>
        [HttpPost]
        public Task<CutoverAuthorizationDto> ApproveAsync([FromBody] ApproveCutoverDto input)
        {
            return _authorizationAppService.ApproveAsync(input);
        }

        /// <summary>Verilmiş onayı geri alır; gerekçe zorunludur.</summary>
        [HttpPost("{id}/revoke")]
        public Task<CutoverAuthorizationDto> RevokeAsync(Guid id, [FromBody] RevokeCutoverApprovalDto input)
        {
            return _authorizationAppService.RevokeAsync(id, input);
        }

        /// <summary>Kutunun onay geçmişi.</summary>
        [HttpGet("by-box/{boxId}")]
        public Task<List<CutoverAuthorizationDto>> GetListForBoxAsync(Guid boxId)
        {
            return _authorizationAppService.GetListForBoxAsync(boxId);
        }

        /// <summary>Kutunun açık onayı; yoksa null.</summary>
        [HttpGet("by-box/{boxId}/open")]
        public Task<CutoverAuthorizationDto?> GetOpenForBoxAsync(Guid boxId)
        {
            return _authorizationAppService.GetOpenForBoxAsync(boxId);
        }
    }
}
