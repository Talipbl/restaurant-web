using Microsoft.AspNetCore.Authorization;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Features;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Permissions;
using Restaurant.Shared.Samples.Dtos;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Identity;

namespace Restaurant.Shared.Samples
{
    public class OrganizationUnitAppService : AppService, IOrganizationUnitAppService
    {
        private readonly CustomOrganizationUnitManager _organizationUnitManager;
        private readonly IOrganizationUnitRepository _organizationUnitRepository;
        private readonly IIdentityUserRepository _userRepository;
            
        public OrganizationUnitAppService(
            CustomOrganizationUnitManager organizationUnitManager,
            IOrganizationUnitRepository organizationUnitRepository,
            IIdentityUserRepository userRepository)
        {
            _organizationUnitManager = organizationUnitManager;
            _organizationUnitRepository = organizationUnitRepository;
            _userRepository = userRepository;
        }

        [Authorize(Policy = SharedPermissions.OrganizationUnits.View)]
        public async Task<OrganizationUnitDto> GetAsync(Guid id)
        {
            var organizationUnit = await _organizationUnitRepository.GetAsync(id);

            var dto = ObjectMapper.Map<OrganizationUnit, OrganizationUnitDto>(organizationUnit);

            // Member count
            dto.MemberCount = (await _userRepository.GetOrganizationUnitsAsync(id)).Count();

            // Child count
            dto.ChildCount = (await _organizationUnitRepository.GetChildrenAsync(organizationUnit.Id)).Count();

            return dto;
        }

        [Authorize(Policy = SharedPermissions.OrganizationUnits.View)]
        public async Task<PagedResultDto<OrganizationUnitDto>> GetListAsync(
            GetOrganizationUnitInput input)
        {
            var organizationUnits = await _organizationUnitRepository.GetListAsync(null, input.MaxResultCount, input.SkipCount);

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                organizationUnits = organizationUnits.Where(ou => ou.DisplayName.Contains(input.Filter, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            var totalCount = await _organizationUnitRepository.GetCountAsync();

            var dtos = ObjectMapper.Map<List<OrganizationUnit>, List<OrganizationUnitDto>>(
                organizationUnits);

            foreach (var dto in dtos)
            {
                var organizationUnit = organizationUnits.FirstOrDefault(unit => unit.Id == dto.Id);
                dto.MemberCount = await _organizationUnitRepository.GetMembersCountAsync(organizationUnit);
                dto.ChildCount = (await _organizationUnitRepository.GetChildrenAsync(organizationUnit.Id)).Count();
            }

            return new PagedResultDto<OrganizationUnitDto>(totalCount, dtos);
        }

        [Authorize(Policy = SharedPermissions.OrganizationUnits.View)]
        public async Task<ListResultDto<OrganizationUnitDto>> GetChildrenAsync(Guid? parentId)
        {
            var organizationUnits = (await _organizationUnitRepository.GetListAsync()).Where(x => x.ParentId == parentId).ToList();

            organizationUnits = organizationUnits.OrderBy(x => x.Code).ToList();

            var dtos = ObjectMapper.Map<List<OrganizationUnit>, List<OrganizationUnitDto>>(
                organizationUnits);

            foreach (var dto in dtos)
            {
                var organizationUnit = organizationUnits.FirstOrDefault(unit => unit.Id == dto.Id);
                dto.MemberCount = await _organizationUnitRepository.GetMembersCountAsync(organizationUnit);
                dto.ChildCount = (await _organizationUnitRepository.GetChildrenAsync(organizationUnit.Id)).Count();
            }

            return new ListResultDto<OrganizationUnitDto>(dtos);
        }

        [Authorize(Policy = SharedPermissions.OrganizationUnits.View)]
        public async Task<ListResultDto<OrganizationUnitDto>> GetRootListAsync()
        {
            return await GetChildrenAsync(null);
        }

        [Authorize(Policy = SharedPermissions.OrganizationUnits.Create)]
        public async Task<OrganizationUnitDto> CreateAsync(
            CreateOrganizationUnitDto input)
        {
            var currentCount = await _organizationUnitRepository.GetCountAsync();
            await QuotaGuard.EnsureNotExceededAsync(
                FeatureChecker, QuotaFeatures.MaxOrganizationUnits, (int)currentCount, L["Feature:Quotas.MaxOrganizationUnits"].Value);

            var organizationUnit = await _organizationUnitManager.CreateAsync(
                input.DisplayName,
                input.ParentId);

            await _organizationUnitRepository.InsertAsync(organizationUnit);

            var dto = ObjectMapper.Map<OrganizationUnit, OrganizationUnitDto>(organizationUnit);
            dto.MemberCount = 0;
            dto.ChildCount = 0;

            return dto;
        }

        [Authorize(Policy = SharedPermissions.OrganizationUnits.Edit)]
        public async Task<OrganizationUnitDto> UpdateAsync(
            Guid id,
            UpdateOrganizationUnitDto input)
        {
            var organizationUnit = await _organizationUnitRepository.GetAsync(id);

            organizationUnit.DisplayName = input.DisplayName;

            await _organizationUnitRepository.UpdateAsync(organizationUnit);
            return await GetAsync(id);
        }

        [Authorize(Policy = SharedPermissions.OrganizationUnits.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            await _organizationUnitManager.DeleteAsync(id);
        }


        [Authorize(Policy = SharedPermissions.OrganizationUnits.Edit)]
        public async Task<OrganizationUnitDto> MoveAsync(
            Guid id,
            MoveOrganizationUnitDto input)
        {
            await _organizationUnitManager.MoveAsync(id, input.NewParentId);

            return await GetAsync(id);
        }

        [Authorize(Policy = SharedPermissions.OrganizationUnits.ManageUsers)]
        public async Task<PagedResultDto<OrganizationUnitUserDto>> GetUsersAsync(
        GetOrganizationUnitUsersInput input)
        {
            var users = await _userRepository.GetUsersInOrganizationUnitAsync(input.OrganizationUnitId);
            var totalCount = users.Count;

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                users = users.Where(u =>
                    u.UserName.Contains(input.Filter) ||
                    u.Name.Contains(input.Filter) ||
                    u.Surname.Contains(input.Filter) ||
                    u.Email.Contains(input.Filter)).ToList();
            }

            if (!input.Sorting.IsNullOrWhiteSpace())
            {
                var sorting = input.Sorting.Split(' ');
                var sortField = sorting[0];
                var sortDirection = sorting.Length > 1 ? sorting[1] : "asc";
                users = sortField switch
                {
                    "UserName" => sortDirection == "asc" ? users.OrderBy(u => u.UserName).ToList() : users.OrderByDescending(u => u.UserName).ToList(),
                    "Name" => sortDirection == "asc" ? users.OrderBy(u => u.Name).ToList() : users.OrderByDescending(u => u.Name).ToList(),
                    "Surname" => sortDirection == "asc" ? users.OrderBy(u => u.Surname).ToList() : users.OrderByDescending(u => u.Surname).ToList(),
                    "Email" => sortDirection == "asc" ? users.OrderBy(u => u.Email).ToList() : users.OrderByDescending(u => u.Email).ToList(),
                    _ => users.OrderBy(u => u.UserName).ToList()
                };
            }
            else
            {
                users = users.OrderBy(u => u.UserName).ToList();
            }

            users = users
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount)
                .ToList();

            var dtos = ObjectMapper.Map<List<IdentityUser>, List<OrganizationUnitUserDto>>(users);
            return new PagedResultDto<OrganizationUnitUserDto>(totalCount, dtos);
        }

        [Authorize(Policy = SharedPermissions.OrganizationUnits.ManageUsers)]
        public async Task<PagedResultDto<UserLookupDto>> GetAvailableUsersAsync(
            GetOrganizationUnitUsersInput input)
        {
            var usersOutOu = (await _userRepository.GetListAsync())?
                .Where(u => !u.OrganizationUnits?.Any(ou => ou.OrganizationUnitId == input.OrganizationUnitId) ?? true).ToList();

            var totalCount = usersOutOu?.Count ?? 0;

            if (!string.IsNullOrWhiteSpace(input.Filter))
            {
                usersOutOu = usersOutOu?.Where(u =>
                    u.UserName.Contains(input.Filter) ||
                    u.Name.Contains(input.Filter) ||
                    u.Surname.Contains(input.Filter) ||
                    u.Email.Contains(input.Filter)).ToList();
            }

            usersOutOu = usersOutOu?
                .OrderBy(u => u.UserName)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount)
                .ToList();

            var dtos = ObjectMapper.Map<List<IdentityUser>, List<UserLookupDto>>(usersOutOu);

            return new PagedResultDto<UserLookupDto>(totalCount, dtos);
        }

        [Authorize(Policy = SharedPermissions.OrganizationUnits.ManageUsers)]
        public async Task AddUserAsync(Guid organizationUnitId, AddUserToOrganizationUnitDto input)
        {
            await _organizationUnitManager.AddUserToOrganizationUnitAsync(input.UserId, organizationUnitId);
        }

        [Authorize(Policy = SharedPermissions.OrganizationUnits.ManageUsers)]
        public async Task RemoveUserAsync(Guid organizationUnitId, Guid userId)
        {
            await _organizationUnitManager.RemoveUserFromOrganizationUnitAsync(userId, organizationUnitId);
        }
    }
}
