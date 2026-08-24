using Restaurant.Shared.Security;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Users;

namespace Restaurant.Shared.Web.Middlewares
{
    /// <summary>
    /// bkz. REST-230 - PIN'i olmayan kullanıcının API isteklerini engeller. Zorunlu yönlendirme
    /// bilinçli olarak burada, tek bir yerden uygulanır - tek tek endpoint'lere if dağıtılmaz.
    ///
    /// Sadece API çağrılarını (React SPA) kapsar; Razor Pages (/Account/* dahil) bu kontrolün
    /// dışındadır - login akışı hâlâ Razor Pages'te ve PIN kavramına bağımlı değil. React tarafı
    /// 428 yanıtını yakalayıp kullanıcıyı PIN kurulum ekranına yönlendirir (bkz. Jira kararı).
    /// </summary>
    public class RequirePinSetupMiddleware : IMiddleware, ITransientDependency
    {
        private const string ApiPathPrefix = "/api";

        /// <summary>PIN durumu/kurulum uçlarının kendisi - aksi halde kullanıcı PIN'i hiç belirleyemez.</summary>
        private const string ExcludedPinApiPathPrefix = "/api/shared/user-pin";

        private readonly ICurrentUser _currentUser;
        private readonly UserPinManager _userPinManager;

        public RequirePinSetupMiddleware(ICurrentUser currentUser, UserPinManager userPinManager)
        {
            _currentUser = currentUser;
            _userPinManager = userPinManager;
        }

        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            if (!_currentUser.IsAuthenticated
                || !context.Request.Path.StartsWithSegments(ApiPathPrefix, StringComparison.OrdinalIgnoreCase)
                || context.Request.Path.StartsWithSegments(ExcludedPinApiPathPrefix, StringComparison.OrdinalIgnoreCase))
            {
                await next(context);
                return;
            }

            if (!await _userPinManager.HasPinAsync(_currentUser.GetId()))
            {
                context.Response.StatusCode = StatusCodes.Status428PreconditionRequired;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync("{\"error\":\"PIN_REQUIRED\"}");
                return;
            }

            await next(context);
        }
    }
}
