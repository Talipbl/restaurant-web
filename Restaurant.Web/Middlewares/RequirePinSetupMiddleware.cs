using Restaurant.Shared.Security;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Users;

namespace Restaurant.Shared.Web.Middlewares
{
    /// <summary>
    /// PIN kurulumu gerektiren uçlar için bir ara yazılım. Kullanıcı PIN belirlemediyse, 428 yanıtı döndürür.
    /// </summary>
    public class RequirePinSetupMiddleware : IMiddleware, ITransientDependency
    {
        private const string ApiPathPrefix = "/api";

        // PIN durumu/kurulum uçlarının kendisi - aksi halde kullanıcı PIN'i hiç belirleyemez.
        private const string ExcludedPinApiPathPrefix = "/api/shared/user-pin";
        private const string ExcludedAppConfigApiPath = "/api/abp/application-configuration";

        // Onboarding uçları - aksi halde kullanıcı onboarding sürecine hiç ulaşamaz.
        private const string ExcludedOnboardingApiPath = "/api/onboarding";

        private readonly ICurrentUser _currentUser;
        private readonly ICurrentTenant _currentTenant;
        private readonly UserPinManager _userPinManager;

        public RequirePinSetupMiddleware(
            ICurrentUser currentUser,
            ICurrentTenant currentTenant,
            UserPinManager userPinManager)
        {
            _currentUser = currentUser;
            _currentTenant = currentTenant;
            _userPinManager = userPinManager;
        }

        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            // PIN gerekliliği, yalnızca kimlik doğrulaması yapılmış ve geçerli bir tenant'a sahip kullanıcılar için geçerlidir.
            if (!_currentUser.IsAuthenticated
                || _currentTenant.Id == null
                || !context.Request.Path.StartsWithSegments(ApiPathPrefix, StringComparison.OrdinalIgnoreCase)
                || context.Request.Path.StartsWithSegments(ExcludedPinApiPathPrefix, StringComparison.OrdinalIgnoreCase)
                || context.Request.Path.StartsWithSegments(ExcludedAppConfigApiPath, StringComparison.OrdinalIgnoreCase)
                || context.Request.Path.StartsWithSegments(ExcludedOnboardingApiPath, StringComparison.OrdinalIgnoreCase))
            {
                await next(context);
                return;
            }

            if (!await _userPinManager.HasPinAsync(_currentUser.GetId()))
            {
                // İstemciye, PIN kurulumu gerektirdiğini belirten bir yanıt döndür.
                context.Response.StatusCode = StatusCodes.Status428PreconditionRequired;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync("{\"error\":\"PIN_REQUIRED\"}");
                return;
            }

            await next(context);
        }
    }
}
