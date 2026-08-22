using Asp.Versioning;
using Microsoft.AspNetCore.Mvc;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Samples;
using Restaurant.Shared.Samples.Dtos;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.AspNetCore.Mvc;

namespace Restaurant.Shared.Controllers
{
    [Area(SharedRemoteServiceConsts.ModuleName)]
    [RemoteService(Name = SharedRemoteServiceConsts.RemoteServiceName)]
    [Route("api/shared/organization-units")]
    public class OrganizationUnitController : AbpControllerBase, IOrganizationUnitAppService
    {
        private readonly IOrganizationUnitAppService _organizationUnitAppService;

        public OrganizationUnitController(IOrganizationUnitAppService organizationUnitAppService)
        {
            _organizationUnitAppService = organizationUnitAppService;
        }

        [HttpGet("{id}")]
        public virtual Task<OrganizationUnitDto> GetAsync(Guid id)
        {
            return _organizationUnitAppService.GetAsync(id);
        }

        [HttpGet]
        public virtual Task<PagedResultDto<OrganizationUnitDto>> GetListAsync(
            [FromQuery] GetOrganizationUnitInput input)
        {
            return _organizationUnitAppService.GetListAsync(input);
        }

        [HttpGet("roots")]
        public virtual Task<ListResultDto<OrganizationUnitDto>> GetRootListAsync()
        {
            return _organizationUnitAppService.GetRootListAsync();
        }

        [HttpGet("children")]
        public virtual Task<ListResultDto<OrganizationUnitDto>> GetChildrenAsync(
            [FromQuery] Guid? parentId)
        {
            return _organizationUnitAppService.GetChildrenAsync(parentId);
        }

        [HttpPost]
        public virtual Task<OrganizationUnitDto> CreateAsync(
            [FromBody] CreateOrganizationUnitDto input)
        {
            return _organizationUnitAppService.CreateAsync(input);
        }

        [HttpPut("{id}")]
        public virtual Task<OrganizationUnitDto> UpdateAsync(
            Guid id,
            [FromBody] UpdateOrganizationUnitDto input)
        {
            return _organizationUnitAppService.UpdateAsync(id, input);
        }

        [HttpDelete("{id}")]
        public virtual Task DeleteAsync(Guid id)
        {
            return _organizationUnitAppService.DeleteAsync(id);
        }

        [HttpPut("{id}/move")]
        public virtual Task<OrganizationUnitDto> MoveAsync(
            Guid id,
            [FromBody] MoveOrganizationUnitDto input)
        {
            return _organizationUnitAppService.MoveAsync(id, input);
        }

        [HttpGet("{id}/users")]
        public Task<PagedResultDto<OrganizationUnitUserDto>> GetUsersAsync(
            Guid id,
            [FromQuery] GetOrganizationUnitUsersInput input)
        {
            input.OrganizationUnitId = id;
            return _organizationUnitAppService.GetUsersAsync(input);
        }

        Task<PagedResultDto<OrganizationUnitUserDto>> IOrganizationUnitAppService.GetUsersAsync(
            GetOrganizationUnitUsersInput input)
        {
            return _organizationUnitAppService.GetUsersAsync(input);
        }

        [HttpGet("available-users")]
        public Task<PagedResultDto<UserLookupDto>> GetAvailableUsersAsync(
            [FromQuery] GetOrganizationUnitUsersInput input)
        {
            return _organizationUnitAppService.GetAvailableUsersAsync(input);
        }

        [HttpPost("{organizationUnitId}/users")]
        public Task AddUserAsync(Guid organizationUnitId, AddUserToOrganizationUnitDto input)
        {
            return _organizationUnitAppService.AddUserAsync(organizationUnitId, input);
        }

        [HttpDelete("{organizationUnitId}/users/{userId}")]
        public Task RemoveUserAsync(Guid organizationUnitId, Guid userId)
        {
            return _organizationUnitAppService.RemoveUserAsync(organizationUnitId, userId);
        }
    }
}
