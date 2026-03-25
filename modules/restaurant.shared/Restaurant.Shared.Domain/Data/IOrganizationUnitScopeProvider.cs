using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Restaurant.Shared.Data
{
    public interface IOrganizationUnitScopeProvider
    {
        /// <summary>
        /// Ensures AccessibleOrganizationUnitIds is populated for this request scope.
        /// Call once early in request pipeline (middleware).
        /// </summary>
        Task EnsureLoadedAsync();

        /// <summary>
        /// Accessible OU ids for current user (including children). Empty means no access.
        /// Safe to read synchronously (it is loaded by EnsureLoadedAsync).
        /// </summary>
        IReadOnlyList<Guid> AccessibleOrganizationUnitIds { get; }

        bool IsLoaded { get; }

        Task<bool> IsAccessibleAsync(Guid organizationUnitId);
    }
}
