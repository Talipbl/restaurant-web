using Microsoft.Extensions.Options;
using Restaurant.Shared.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;

namespace Restaurant.SiteController.Middlewares
{
    /// <summary>
    /// Kutunun kiracısını ve şubesini HER istek için sabitler. Bulut host'unda bu iki bilgi
    /// istekten çözülür (tenant resolver zinciri + <c>CurrentOrganizationUnitMiddleware</c>);
    /// kutuda çözülecek bir şey yoktur, ikisi de yapılandırmadan gelir.
    ///
    /// Kiracı, <c>UseUnitOfWork</c>'ten ÖNCE set edilmek zorundadır — bulut hattındaki
    /// "resolver'lar UoW'den önce çalışır" kuralının kutudaki karşılığı budur; sonra set edilirse
    /// UoW yanlış (boş) kiracıyla açılır.
    ///
    /// Şube için <see cref="ICurrentOrganizationUnit"/> kullanılır ve bu servis Singleton +
    /// AsyncLocal'dir; sözleşme kutuda da korunur (bkz. ADR.md → Şube izolasyonu). Değer istek
    /// başına AsyncLocal üzerinden taşınır, tek örnek olması EF query filter closure'ının ilk
    /// isteğe kilitlenmesini önler.
    /// </summary>
    public class SiteScopeMiddleware : IMiddleware, ITransientDependency
    {
        private readonly ICurrentTenant _currentTenant;
        private readonly ICurrentOrganizationUnit _currentOrganizationUnit;
        private readonly SiteControllerOptions _options;

        public SiteScopeMiddleware(
            ICurrentTenant currentTenant,
            ICurrentOrganizationUnit currentOrganizationUnit,
            IOptions<SiteControllerOptions> options)
        {
            _currentTenant = currentTenant;
            _currentOrganizationUnit = currentOrganizationUnit;
            _options = options.Value;
        }

        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            using (_currentTenant.Change(_options.TenantId))
            {
                _currentOrganizationUnit.Change(_options.OrganizationUnitId);
                await next(context);
            }
        }
    }
}
