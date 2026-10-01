using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Onboarding;
using Restaurant.Shared.Security;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Web.Middlewares
{
    /// <summary>
    /// İlk kurulum tamamlanmamışsa kullanıcıyı onboarding wizard'a yönlendiren middleware.
    /// </summary>
    public class OnboardingEnforcementMiddleware : IMiddleware, ITransientDependency
    {
        private readonly ICurrentTenant _currentTenant;
        private readonly IOptions<OnboardingEnforcementOptions> _options;

        public OnboardingEnforcementMiddleware(
            ICurrentTenant currentTenant,
            IOptions<OnboardingEnforcementOptions> options)
        {
            _currentTenant = currentTenant;
            _options = options;
        }

        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            if (!_options.Value.EnforcementEnabled
                || _currentTenant.Id == null
                || OnboardingEnforcementPolicy.IsExempt(context.Request.Path.Value))
            {
                await next(context);
                return;
            }

            // Statik dosyalar ve endpoint'e bağlanmamış istekler kapsam dışı - aksi halde
            // wizard'ın kendi CSS/JS dosyaları da yönlendirilirdi.
            if (context.GetEndpoint()?.Metadata.GetMetadata<ActionDescriptor>() == null)
            {
                await next(context);
                return;
            }

            if (context.User.Identity?.IsAuthenticated != true
                || !context.User.HasClaim(OnboardingClaimTypes.OnboardingPending, OnboardingClaimTypes.TrueValue))
            {
                await next(context);
                return;
            }

            if (OnboardingEnforcementPolicy.IsApiRequest(context.Request.Path.Value))
            {
                // İstemci 428'i yakalayıp kullanıcıyı ilgili kurulum ekranına götürür.
                context.Response.StatusCode = StatusCodes.Status428PreconditionRequired;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync("{\"error\":\"ONBOARDING_REQUIRED\"}");
                return;
            }

            context.Response.Redirect(OnboardingEnforcementPolicy.OnboardingPath);
        }
    }
}
