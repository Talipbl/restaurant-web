using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Samples;
using Restaurant.Shared.Samples.Dtos;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [Authorize]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/shared/organization-unit-contexts")]
    public class OrganizationUnitContextController : AbpControllerBase, IOrganizationUnitContextAppService
    {
        private readonly IOrganizationUnitContextAppService _organizationUnitContextAppService;

        public OrganizationUnitContextController(IOrganizationUnitContextAppService organizationUnitContextAppService)
        {
            _organizationUnitContextAppService = organizationUnitContextAppService;
        }

        [HttpDelete]
        [Route("clear-current-ou")]
        public Task ClearCurrentOrganizationUnitAsync()
        {
            return _organizationUnitContextAppService.ClearCurrentOrganizationUnitAsync();
        }

        [HttpGet]
        [Route("current-ou")]
        public Task<OrganizationUnitContextDto> GetAsync()
        {
            return _organizationUnitContextAppService.GetAsync();
        }

        [HttpPost]
        [Route("set-current-ou")]
        public Task SetCurrentOrganizationUnitAsync(SetCurrentOrganizationUnitDto input)
        {
            return _organizationUnitContextAppService.SetCurrentOrganizationUnitAsync(input);
        }
    }
}
