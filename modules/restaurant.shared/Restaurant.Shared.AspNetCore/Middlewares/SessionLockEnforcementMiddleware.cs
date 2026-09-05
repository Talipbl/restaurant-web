using System;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Restaurant.Shared.Security;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Middlewares
{
    /// <summary>
    /// Oturum kilidi etkinleştirildiğinde, oturum kilitli kullanıcıların tüm uç noktalarına erişimini engelleyen bir ara yazılım. Kilitli kullanıcılar, yalnızca belirli uç noktalara (kilidi açma ve PIN durumu) erişebilir. Diğer tüm uç noktalara erişim 423 Locked yanıtıyla reddedilir.
    /// </summary>
    public class SessionLockEnforcementMiddleware : IMiddleware, ITransientDependency
    {
        private const string UnlockApiPath = "/api/shared/session-lock/unlock";

        // SPA başlangıcında route guard bu endpoint'ten PIN kurulum durumunu okur. Kilitli
        // kullanıcı için bu küçük, salt-okunur bilgi erişilebilir olmazsa protected layout
        // hiç render edilmez ve kullanıcının kilidi açacağı overlay de gösterilemez.
        private const string PinStatusApiPath = "/api/shared/user-pin/status";

        // Bu uç nokta, kilitli kullanıcı için salt-okunur bilgi erişilebilir olmalıdır.
        // Bu uç nokta, kilitli kullanıcı için frontend'in auth bootstrap'ının çalışmasına izin verir ve kilitli kullanıcıya SessionLockOverlay'i render etme olanağı sağlar.
        private const string ApplicationConfigurationApiPath = "/api/abp/application-configuration";

        // Kutunun yerel giriş/çıkış ucu (bkz. REST-297). Kilitli kullanıcı OTURUM KAPATABİLMELİ:
        // kapatamazsa kutu o kullanıcıda kilitli kalır ve vardiyayı devralacak kasiyer giriş
        // yapamaz. Bulutta böyle bir yol yok, sabit orada da zararsız.
        private const string BranchBoxAccountPathPrefix = "/api/branchbox/account";

        private readonly ICurrentTenant _currentTenant;

        public SessionLockEnforcementMiddleware(ICurrentTenant currentTenant)
        {
            _currentTenant = currentTenant;
        }

        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            // Oturum kilidi, çok kiracılı bir ortamda yalnızca kiracı düzeyinde uygulanır. Kiracı yoksa, oturum kilidi uygulanmaz.
            if (_currentTenant.Id == null
                || context.Request.Path.StartsWithSegments(UnlockApiPath, StringComparison.OrdinalIgnoreCase)
                || (HttpMethods.IsGet(context.Request.Method)
                    && context.Request.Path.StartsWithSegments(PinStatusApiPath, StringComparison.OrdinalIgnoreCase))
                || (HttpMethods.IsGet(context.Request.Method)
                    && context.Request.Path.StartsWithSegments(ApplicationConfigurationApiPath, StringComparison.OrdinalIgnoreCase))
                || context.Request.Path.StartsWithSegments(BranchBoxAccountPathPrefix, StringComparison.OrdinalIgnoreCase))
            {
                await next(context);
                return;
            }

            if (context.GetEndpoint()?.Metadata.GetMetadata<ActionDescriptor>() == null)
            {
                await next(context);
                return;
            }

            if (context.User.Identity?.IsAuthenticated == true
                && context.User.HasClaim(SessionLockClaimTypes.SessionLocked, SessionLockClaimTypes.TrueValue))
            {
                context.Response.StatusCode = StatusCodes.Status423Locked;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync("{\"error\":\"SESSION_LOCKED\"}");
                return;
            }

            await next(context);
        }
    }
}
