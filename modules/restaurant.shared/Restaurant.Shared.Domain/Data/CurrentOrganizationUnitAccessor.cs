using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Users;

namespace Restaurant.Shared.Data
{
    /// <summary>
    /// Service to get current user's accessible organization unit ids.
    /// </summary>
    public class CurrentOrganizationUnitAccessor : ITransientDependency
    {
        private readonly ICurrentUser _currentUser;
        private readonly IIdentityUserRepository _userRepository;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;
        private readonly ILogger<CurrentOrganizationUnitAccessor> _logger;

        public CurrentOrganizationUnitAccessor(
            ICurrentUser currentUser,
            IIdentityUserRepository userRepository,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository,
            ILogger<CurrentOrganizationUnitAccessor> logger)
        {
            _currentUser = currentUser;
            _userRepository = userRepository;
            _organizationUnitRepository = organizationUnitRepository;
            _logger = logger;
        }

        /// <summary>
        /// Get current user's organization unit ids including all children OUs.
        /// Returns empty list if user has no OU assignment (will be filtered in data filter).
        /// </summary>
        public virtual async Task<List<Guid>> GetAccessibleOrganizationUnitIdsAsync()
        {
            if (!_currentUser.Id.HasValue)
            {
                _logger.LogWarning("Current user id is null. No organization units accessible.");
                return new List<Guid>();
            }

            try
            {
                // Get user with organization units
                var user = await _userRepository.GetAsync(_currentUser.Id.Value, includeDetails: true);

                if (user.OrganizationUnits == null || !user.OrganizationUnits.Any())
                {
                    _logger.LogDebug("User {UserId} has no organization unit assignments.", user.Id);
                    return new List<Guid>();
                }

                var userOUIds = user.OrganizationUnits.Select(ou => ou.OrganizationUnitId).ToList();

                // Get user's organization units
                var userOUs = await _organizationUnitRepository.GetListAsync(ou => userOUIds.Contains(ou.Id));

                if (!userOUs.Any())
                {
                    _logger.LogWarning("User {UserId} has OU assignments but OUs not found in database.", user.Id);
                    return new List<Guid>();
                }

                // Get all organization units (to find children)
                var allOUs = await _organizationUnitRepository.GetListAsync();

                var accessibleOUIds = new List<Guid>();

                foreach (var userOU in userOUs)
                {
                    // Add the user's OU
                    accessibleOUIds.Add(userOU.Id);

                    // Find all child OUs using Code hierarchy
                    var childOUs = allOUs.Where(ou =>
                        ou.Code.StartsWith(userOU.Code + ".") &&
                        ou.Id != userOU.Id);

                    accessibleOUIds.AddRange(childOUs.Select(ou => ou.Id));
                }

                var distinctOUIds = accessibleOUIds.Distinct().ToList();

                _logger.LogDebug(
                    "User {UserId} has access to {Count} organization units (including children).",
                    user.Id,
                    distinctOUIds.Count);

                return distinctOUIds;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting accessible organization units for user {UserId}", _currentUser.Id);
                return new List<Guid>();
            }
        }
    }
}
