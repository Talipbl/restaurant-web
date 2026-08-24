using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Security;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [Authorize]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/shared/session-lock-audit-log")]
    public class SessionLockAuditLogController : AbpControllerBase, ISessionLockAuditLogAppService
    {
        private readonly ISessionLockAuditLogAppService _sessionLockAuditLogAppService;

        public SessionLockAuditLogController(ISessionLockAuditLogAppService sessionLockAuditLogAppService)
        {
            _sessionLockAuditLogAppService = sessionLockAuditLogAppService;
        }

        [HttpGet]
        public Task<PagedResultDto<SessionLockAuditLogDto>> GetListAsync(GetSessionLockAuditLogListInput input)
        {
            return _sessionLockAuditLogAppService.GetListAsync(input);
        }
    }
}
