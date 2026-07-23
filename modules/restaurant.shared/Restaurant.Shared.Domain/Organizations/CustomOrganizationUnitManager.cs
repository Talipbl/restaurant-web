using Restaurant.Shared.Constants;
using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Services;
using Volo.Abp.Identity;

namespace Restaurant.Shared.Organizations
{
    public class CustomOrganizationUnitManager : DomainService
    {
        private readonly IOrganizationUnitRepository _organizationUnitRepository;
        private readonly IIdentityUserRepository _userRepository;
        private static readonly PropertyInfo CodeProperty;
        private static readonly PropertyInfo ParentIdProperty;

        static CustomOrganizationUnitManager()
        {
            CodeProperty = typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.Code));
            ParentIdProperty = typeof(OrganizationUnit).GetProperty(nameof(OrganizationUnit.ParentId));
        }
        public CustomOrganizationUnitManager(
            IOrganizationUnitRepository organizationUnitRepositoryWithUsers,
            IIdentityUserRepository userRepository)
        {
            _userRepository = userRepository;
            _organizationUnitRepository = organizationUnitRepositoryWithUsers;
        }

        public virtual async Task<OrganizationUnit> CreateAsync(
            string displayName,
            Guid? parentId = null)
        {
            Check.NotNullOrWhiteSpace(displayName, nameof(displayName));
            Check.Length(displayName, nameof(displayName), OrganizationConsts.MaxDisplayNameLength);

            var code = await GenerateNextCodeAsync(parentId);

            var organizationUnit = new OrganizationUnit(
                GuidGenerator.Create(),
                displayName,
                parentId,
                CurrentTenant.Id
            );

            SetCode(organizationUnit, code);

            return organizationUnit;
        }

        public virtual async Task<string> GenerateNextCodeAsync(Guid? parentId)
        {
            if (parentId == null)
            {
                var lastRootOU = (await _organizationUnitRepository.GetListAsync())
                    .OrderByDescending(ou => ou.Code)
                    .FirstOrDefault(ou => ou.ParentId == null);

                if (lastRootOU == null)
                {
                    return OrganizationUnit.CreateCode(1);
                }

                return OrganizationUnit.CalculateNextCode(lastRootOU.Code);
            }

            var parent = await _organizationUnitRepository.GetAsync(parentId.Value);

            var lastChildOU = (await _organizationUnitRepository.GetListAsync())
                .OrderByDescending(ou => ou.Code)
                .FirstOrDefault(ou =>
                    ou.ParentId == parentId &&
                    ou.Code.StartsWith(parent.Code + OrganizationConsts.CodeSeparator));

            if (lastChildOU == null)
            {
                return OrganizationUnit.AppendCode(parent.Code, OrganizationUnit.CreateCode(1));
            }

            var lastCode = OrganizationUnit.GetLastUnitCode(lastChildOU.Code);
            var nextNumber = int.Parse(lastCode) + 1;

            return OrganizationUnit.AppendCode(parent.Code, OrganizationUnit.CreateCode(nextNumber));
        }

        public virtual async Task DeleteAsync(Guid id)
        {
            var organizationUnit = await _organizationUnitRepository.GetAsync(id);

            var childCount = (await _organizationUnitRepository
                .GetListAsync()).Count(ou => ou.ParentId == id);

            if (childCount > 0)
            {
                throw new BusinessException(SharedErrorCodes.HasChildren)
                    .WithData("DisplayName", organizationUnit.DisplayName);
            }

            await _organizationUnitRepository.DeleteAsync(organizationUnit);
        }

        public virtual async Task MoveAsync(Guid id, Guid? parentId)
        {
            var organizationUnit = await _organizationUnitRepository.GetAsync(id);

            if (organizationUnit.ParentId == parentId)
            {
                return;
            }

            if (parentId.HasValue)
            {
                await ValidateMoveAsync(organizationUnit, parentId.Value);
            }

            var oldCode = organizationUnit.Code;
            var newCode = await GenerateNextCodeAsync(parentId);

            SetCode(organizationUnit, newCode);
            SetParentId(organizationUnit, parentId);

            await UpdateChildCodesAsync(organizationUnit, oldCode);
        }

        public virtual async Task AddUserToOrganizationUnitAsync(Guid userId, Guid organizationUnitId)
        {
            var user = await _userRepository.GetAsync(userId);

            var organizationUnit = await _organizationUnitRepository.GetAsync(organizationUnitId);

            var isInOrganizationUnit = user.OrganizationUnits.Any(ou => ou.OrganizationUnitId == organizationUnitId);
            if (isInOrganizationUnit)
                throw new BusinessException(SharedErrorCodes.UserAlreadyInOrganizationUnit)
                    .WithData("UserName", user.UserName)
                    .WithData("OrganizationUnitName", organizationUnit.DisplayName);

            user.AddOrganizationUnit(organizationUnitId);

            await _userRepository.UpdateAsync(user, autoSave: true);
        }

        public virtual async Task RemoveUserFromOrganizationUnitAsync(Guid userId, Guid organizationUnitId)
        {
            var user = await _userRepository.GetAsync(userId);

            var isInOrganizationUnit = user.OrganizationUnits.Any(ou => ou.OrganizationUnitId == organizationUnitId);
            if (!isInOrganizationUnit)
            {
                return;
            }

            user.RemoveOrganizationUnit(organizationUnitId);

            await _userRepository.UpdateAsync(user, autoSave: true);
        }

        private async Task ValidateMoveAsync(OrganizationUnit organizationUnit, Guid newParentId)
        {
            // Kendisine taşınamaz
            if (organizationUnit.Id == newParentId)
            {
                throw new BusinessException(SharedErrorCodes.CannotMoveToSelf);
            }

            // Alt birimlerine taşınamaz
            var parent = await _organizationUnitRepository.GetAsync(newParentId);
            if (parent.Code.StartsWith(organizationUnit.Code + "."))
            {
                throw new BusinessException(SharedErrorCodes.CannotMoveToDescendant);
            }
        }

        private async Task UpdateChildCodesAsync(OrganizationUnit organizationUnit, string oldCode)
        {
            var children = (await _organizationUnitRepository
                .GetListAsync()).Where(ou => ou.Code.StartsWith(oldCode + ".")).ToList();

            foreach (var child in children)
            {
                // Eski prefixi yeni prefix ile değiştir
                var newChildCode = organizationUnit.Code + child.Code.Substring(oldCode.Length);
                SetCode(child, newChildCode);
            }

            if (children.Any())
            {
                await _organizationUnitRepository.UpdateManyAsync(children);
            }
        }

        // Reflection helper metodları
        private static void SetCode(OrganizationUnit organizationUnit, string code)
        {
            CodeProperty?.SetValue(organizationUnit, code);
        }

        private static void SetParentId(OrganizationUnit organizationUnit, Guid? parentId)
        {
            ParentIdProperty?.SetValue(organizationUnit, parentId);
        }
    }
}
