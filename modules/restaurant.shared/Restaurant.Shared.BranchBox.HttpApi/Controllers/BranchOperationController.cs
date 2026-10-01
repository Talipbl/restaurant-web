using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Organizations;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [Authorize]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/shared/branch-operations")]
    public class BranchOperationController : AbpControllerBase, IBranchOperationAppService
    {
        private readonly IBranchOperationAppService _branchOperationAppService;

        public BranchOperationController(IBranchOperationAppService branchOperationAppService)
        {
            _branchOperationAppService = branchOperationAppService;
        }

        [HttpGet]
        [Route("frozen-branches")]
        public Task<List<FrozenBranchWarningDto>> GetFrozenBranchesAsync()
        {
            return _branchOperationAppService.GetFrozenBranchesAsync();
        }
    }
}
