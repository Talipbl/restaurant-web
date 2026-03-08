using Restaurant.Shared.Dtos;
using Restaurant.Shared.Samples.Dtos;
using System;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Restaurant.Shared.Samples
{
    public interface IOrganizationUnitAppService : IApplicationService
    {
        Task<OrganizationUnitDto> GetAsync(Guid id);
        Task<PagedResultDto<OrganizationUnitDto>> GetListAsync(GetOrganizationUnitInput input);
        Task<ListResultDto<OrganizationUnitDto>> GetChildrenAsync(Guid? parentId);
        Task<ListResultDto<OrganizationUnitDto>> GetRootListAsync();
        Task<OrganizationUnitDto> CreateAsync(CreateOrganizationUnitDto input);
        Task<OrganizationUnitDto> UpdateAsync(Guid id, UpdateOrganizationUnitDto input);
        Task DeleteAsync(Guid id);
        Task<OrganizationUnitDto> MoveAsync(Guid id, MoveOrganizationUnitDto input);

        Task<PagedResultDto<OrganizationUnitUserDto>> GetUsersAsync(GetOrganizationUnitUsersInput input);
        Task<PagedResultDto<UserLookupDto>> GetAvailableUsersAsync(GetOrganizationUnitUsersInput input);
        Task AddUserAsync(Guid organizationUnitId, AddUserToOrganizationUnitDto input);
        Task RemoveUserAsync(Guid organizationUnitId, Guid userId);
    }
}
