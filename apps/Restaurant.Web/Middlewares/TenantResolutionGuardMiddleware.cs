using Microsoft.AspNetCore.Authentication;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Users;

namespace Restaurant.Shared.Web.Middlewares
{
    /// <summary>
    /// Kimliği doğrulanmış bir kullanıcının oturum claim'indeki kiracı, bu istek
    /// için host'tan çözülen kiracıdan (CurrentTenant) farklıysa oturum
    /// sessizce kapatılır ve kullanıcı giriş sayfasına düşer.
    /// </summary>
    public class TenantResolutionGuardMiddleware : IMiddleware, ITransientDependency
    {
        private const string ApiPathPrefix = "/api";

        private readonly ICurrentUser _currentUser;
        private readonly ICurrentTenant _currentTenant;

        public TenantResolutionGuardMiddleware(ICurrentUser currentUser, ICurrentTenant currentTenant)
        {
            _currentUser = currentUser;
            _currentTenant = currentTenant;
        }

        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            if (_currentUser.IsAuthenticated && _currentUser.TenantId != _currentTenant.Id)
            {
                await context.SignOutAsync();

                if (context.Request.Path.StartsWithSegments(ApiPathPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return;
                }

                context.Response.Redirect("/Account/Login");
                return;
            }

            await next(context);
        }
    }
}
