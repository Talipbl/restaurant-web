using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Security;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [Authorize]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/shared/session-lock")]
    public class SessionLockController : AbpControllerBase, ISessionLockAppService
    {
        private readonly ISessionLockAppService _sessionLockAppService;

        public SessionLockController(ISessionLockAppService sessionLockAppService)
        {
            _sessionLockAppService = sessionLockAppService;
        }

        [HttpPost]
        [Route("lock")]
        public Task LockAsync()
        {
            return _sessionLockAppService.LockAsync();
        }

        [HttpPost]
        [Route("unlock")]
        public Task UnlockAsync(VerifyPinDto input)
        {
            return _sessionLockAppService.UnlockAsync(input);
        }
    }
}
