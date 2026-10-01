using Microsoft.Extensions.Options;
using Restaurant.Shared.Authority;
using Restaurant.Shared.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;

namespace Restaurant.BranchBox.Middlewares
{
    /// <summary>
    /// Kutunun kiracısını ve şubesini HER istek için sabitler. Bulut host'unda bu iki bilgi
    /// istekten çözülür (tenant resolver zinciri + <c>CurrentOrganizationUnitMiddleware</c>);
    /// kutuda çözülecek bir şey yoktur, ikisi de yapılandırmadan gelir.
    /// </summary>
    public class BranchBoxScopeMiddleware : IMiddleware, ITransientDependency
    {
        private readonly ICurrentTenant _currentTenant;
        private readonly ICurrentOrganizationUnit _currentOrganizationUnit;
        private readonly IWriteAuthorityContext _writeAuthorityContext;
        private readonly BranchBoxOptions _options;

        public BranchBoxScopeMiddleware(
            ICurrentTenant currentTenant,
            ICurrentOrganizationUnit currentOrganizationUnit,
            IWriteAuthorityContext writeAuthorityContext,
            IOptions<BranchBoxOptions> options)
        {
            _currentTenant = currentTenant;
            _currentOrganizationUnit = currentOrganizationUnit;
            _writeAuthorityContext = writeAuthorityContext;
            _options = options.Value;
        }

        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            using (_currentTenant.Change(_options.TenantId))
            using (_writeAuthorityContext.Change(WriteAuthority.Branch(_options.OrganizationUnitId)))
            {
                _currentOrganizationUnit.Change(_options.OrganizationUnitId);
                await next(context);
            }
        }
    }
}
