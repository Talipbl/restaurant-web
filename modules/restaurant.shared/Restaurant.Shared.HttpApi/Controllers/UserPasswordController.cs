using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Security;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    /// <summary>UserPinController İLE AYNI desen - shared modülde controller'lar el ile yazılır.</summary>
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [Authorize]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/shared/user-password")]
    public class UserPasswordController : AbpControllerBase, IUserPasswordAdminAppService
    {
        private readonly IUserPasswordAdminAppService _userPasswordAdminAppService;

        public UserPasswordController(IUserPasswordAdminAppService userPasswordAdminAppService)
        {
            _userPasswordAdminAppService = userPasswordAdminAppService;
        }

        [HttpPost]
        [Route("{userId}/reset")]
        public Task ResetPasswordAsync(Guid userId, ResetUserPasswordDto input)
        {
            return _userPasswordAdminAppService.ResetPasswordAsync(userId, input);
        }
    }
}
