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
    [Route("api/shared/user-pin")]
    public class UserPinController : AbpControllerBase, IUserPinAppService
    {
        private readonly IUserPinAppService _userPinAppService;

        public UserPinController(IUserPinAppService userPinAppService)
        {
            _userPinAppService = userPinAppService;
        }

        [HttpGet]
        [Route("status")]
        public Task<PinStatusDto> GetStatusAsync()
        {
            return _userPinAppService.GetStatusAsync();
        }

        [HttpPost]
        [Route("set-initial")]
        public Task SetInitialPinAsync(SetInitialPinDto input)
        {
            return _userPinAppService.SetInitialPinAsync(input);
        }

        [HttpPost]
        [Route("change")]
        public Task ChangePinAsync(ChangePinDto input)
        {
            return _userPinAppService.ChangePinAsync(input);
        }

        [HttpPost]
        [Route("reset")]
        public Task ResetPinAsync(SetInitialPinDto input)
        {
            return _userPinAppService.ResetPinAsync(input);
        }
    }
}
