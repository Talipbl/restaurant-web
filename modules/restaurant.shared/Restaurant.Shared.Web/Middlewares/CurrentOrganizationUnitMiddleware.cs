using Microsoft.AspNetCore.Http;
using Restaurant.Shared.Data;
using System;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Users;

namespace Restaurant.Shared.Web.Middlewares
{
    public class CurrentOrganizationUnitMiddleware : IMiddleware, ITransientDependency
    {
        public const string HeaderName = "X-OrganizationUnitId";

        private readonly ICurrentUser _currentUser;
        private readonly ICurrentOrganizationUnit _currentOrganizationUnit;
        private readonly IOrganizationUnitScopeProvider _ouScopeProvider;

        public CurrentOrganizationUnitMiddleware(
            ICurrentUser currentUser,
            ICurrentOrganizationUnit currentOrganizationUnit,
            IOrganizationUnitScopeProvider ouScopeProvider)
        {
            _currentUser = currentUser;
            _currentOrganizationUnit = currentOrganizationUnit;
            _ouScopeProvider = ouScopeProvider;
        }

        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            if (!_currentUser.IsAuthenticated)
            {
                await next(context);
                return;
            }

            // 1) Preload accessible OU list for sync DbContext filter usage.
            // Fetch (async) + Commit (senkron) bilinçli olarak ayrı: EnsureLoadedAsync'in kendi
            // içindeki commit, bu metodu (InvokeAsync'i) çağırana asla yansımaz (.NET AsyncLocal
            // semantiği). Commit'in next(context) ile devam eden request'in GERİ KALANINA doğru
            // yayılması için burada, middleware'in KENDİ senkron akışında yapılması gerekiyor.
            var accessibleOuIds = await _ouScopeProvider.FetchAccessibleOrganizationUnitIdsAsync();
            _ouScopeProvider.CommitAccessibleOrganizationUnitIds(accessibleOuIds);

            // 2) Optional: set CurrentOU from header
            if (!context.Request.Headers.TryGetValue(HeaderName, out var headerValues) ||
                headerValues.Count == 0)
            {
                await next(context);
                return;
            }

            if (!Guid.TryParse(headerValues[0], out var ouId))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsync($"Invalid {HeaderName} header value.");
                return;
            }

            if (!await _ouScopeProvider.IsAccessibleAsync(ouId))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsync("OrganizationUnitId is not accessible for current user.");
                return;
            }

            _currentOrganizationUnit.Change(ouId);

            await next(context);
        }
    }
}
