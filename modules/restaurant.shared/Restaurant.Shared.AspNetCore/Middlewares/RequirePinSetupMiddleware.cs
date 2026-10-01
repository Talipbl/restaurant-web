using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Restaurant.Shared.Security;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Users;

namespace Restaurant.Shared.Middlewares
{
    /// <summary>
    /// PIN kurulumu gerektiren uçlar için bir ara yazılım. Kullanıcı PIN belirlemediyse, 428 yanıtı döndürür.
    ///
    /// <para>
    /// bkz. REST-297 - bu sınıf bulut host'undan buraya taşındı; şube kutusunun da aynı zorlamayı
    /// uygulaması gerekiyor. Kutuda tetiklenme yolu farklı: kutuya giriş zaten PIN ile yapıldığı
    /// için PIN'siz giriş olamaz, ama PIN merkezde SİLİNİRSE kimlik senkronu yerel kaydı kaldırır
    /// ve sonraki istek buradan 428 alır.
    /// </para>
    /// </summary>
    public class RequirePinSetupMiddleware : IMiddleware, ITransientDependency
    {
        private const string ApiPathPrefix = "/api";

        // PIN durumu/kurulum uçlarının kendisi - aksi halde kullanıcı PIN'i hiç belirleyemez.
        private const string ExcludedPinApiPathPrefix = "/api/shared/user-pin";
        private const string ExcludedAppConfigApiPath = "/api/abp/application-configuration";

        // Onboarding uçları - aksi halde kullanıcı onboarding sürecine hiç ulaşamaz.
        private const string ExcludedOnboardingApiPath = "/api/onboarding";

        // Kutunun yerel giriş/çıkış ucu (bkz. REST-297). PIN'i olmayan kullanıcının OTURUM
        // KAPATABİLMESİ gerekir; kapatamazsa kutuda kilitli kalır ve başka kimse giriş yapamaz.
        // Bulutta böyle bir yol yok, sabit orada da zararsız.
        private const string ExcludedBranchBoxAccountPathPrefix = "/api/branchbox/account";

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
                || context.Request.Path.StartsWithSegments(ExcludedOnboardingApiPath, StringComparison.OrdinalIgnoreCase)
                || context.Request.Path.StartsWithSegments(ExcludedBranchBoxAccountPathPrefix, StringComparison.OrdinalIgnoreCase))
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
