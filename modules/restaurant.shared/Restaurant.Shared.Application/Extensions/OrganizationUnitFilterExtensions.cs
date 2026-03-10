using Restaurant.Shared.Data;
using Restaurant.Shared.Permissions;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Shared.Extensions
{
    public static class OrganizationUnitFilterExtensions
    {
        /// <summary>
        /// Disable OU filter if user has ViewAll permission (Admin)
        /// </summary>
        public static async Task<IDisposable> MaybeDisableOrganizationUnitFilterAsync(
            this IAbpLazyServiceProvider serviceProvider)
        {
            var permissionChecker = serviceProvider.LazyGetRequiredService<IPermissionChecker>();
            var dataFilter = serviceProvider.LazyGetRequiredService<IDataFilter>();

            var hasViewAllPermission = await permissionChecker.IsGrantedAsync(
                SharedPermissions.OrganizationUnits.ViewAll);

            if (hasViewAllPermission)
            {
                // Admin kullanıcı - OU filtresini devre dışı bırak
                return dataFilter.Disable<IOrganizationUnitDataFilter>();
            }

            // Normal kullanıcı - filtre aktif kalsın
            return new DisposeAction(() => { });
        }

        private class DisposeAction : IDisposable
        {
            private readonly Action _action;

            public DisposeAction(Action action)
            {
                _action = action;
            }

            public void Dispose()
            {
                _action?.Invoke();
            }
        }
    }
}
