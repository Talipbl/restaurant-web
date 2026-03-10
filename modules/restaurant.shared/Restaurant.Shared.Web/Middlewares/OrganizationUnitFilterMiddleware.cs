using Microsoft.AspNetCore.Http;
using Restaurant.Shared.Data;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Users;

namespace Restaurant.Shared.Web.Middlewares
{
    /// <summary>
    /// Middleware to automatically set organization unit filter for each request.
    /// </summary>
    public class OrganizationUnitFilterMiddleware : IMiddleware, ITransientDependency
    {
        private readonly ICurrentUser _currentUser;
        private readonly CurrentOrganizationUnitAccessor _organizationUnitAccessor;
        private readonly IOrganizationUnitDataFilter _organizationUnitDataFilter;

        public OrganizationUnitFilterMiddleware(
            ICurrentUser currentUser,
            CurrentOrganizationUnitAccessor organizationUnitAccessor,
            IOrganizationUnitDataFilter organizationUnitDataFilter)
        {
            _currentUser = currentUser;
            _organizationUnitAccessor = organizationUnitAccessor;
            _organizationUnitDataFilter = organizationUnitDataFilter;
        }

        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            // Sadece authenticated kullanıcılar için
            if (_currentUser.IsAuthenticated)
            {
                // Kullanıcının erişebileceği OU'ları al
                var accessibleOUIds = await _organizationUnitAccessor.GetAccessibleOrganizationUnitIdsAsync();

                // Data filter'a set et
                _organizationUnitDataFilter.SetOrganizationUnitIds(accessibleOUIds);
            }

            await next(context);
        }
    }
}
