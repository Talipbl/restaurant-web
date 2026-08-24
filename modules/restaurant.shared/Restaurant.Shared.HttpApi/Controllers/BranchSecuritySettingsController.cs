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
    [Route("api/shared/branch-security-settings")]
    public class BranchSecuritySettingsController : AbpControllerBase, IBranchSecuritySettingsAppService
    {
        private readonly IBranchSecuritySettingsAppService _branchSecuritySettingsAppService;

        public BranchSecuritySettingsController(IBranchSecuritySettingsAppService branchSecuritySettingsAppService)
        {
            _branchSecuritySettingsAppService = branchSecuritySettingsAppService;
        }

        [HttpGet]
        public Task<BranchSecuritySettingsDto> GetSettingsAsync()
        {
            return _branchSecuritySettingsAppService.GetSettingsAsync();
        }

        [HttpPut]
        public Task<BranchSecuritySettingsDto> UpdateSettingsAsync(UpdateBranchSecuritySettingsDto input)
        {
            return _branchSecuritySettingsAppService.UpdateSettingsAsync(input);
        }
    }
}
