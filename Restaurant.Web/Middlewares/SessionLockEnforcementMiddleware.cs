using Microsoft.AspNetCore.Mvc.Abstractions;
using Restaurant.Shared.Security;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Web.Middlewares
{
    public class SessionLockEnforcementMiddleware : IMiddleware, ITransientDependency
    {
        private const string UnlockApiPath = "/api/shared/session-lock/unlock";
        // SPA başlangıcında route guard bu endpoint'ten PIN kurulum durumunu okur. Kilitli
        // kullanıcı için bu küçük, salt-okunur bilgi erişilebilir olmazsa protected layout
        // hiç render edilmez ve kullanıcının kilidi açacağı overlay de gösterilemez.
        private const string PinStatusApiPath = "/api/shared/user-pin/status";

        // bkz. FED-160 canlı bulgusu - aynı gerekçe: kilitli bir kullanıcı sayfayı yenilediğinde
        // bu uç nokta 423 dönerse, frontend'in auth bootstrap'ı "giriş yapılmamış" sanıp login'e
        // geri döner - SessionLockOverlay'in kendisi hiç render edilemez, kullanıcı kilidi
        // AÇAMAZ (bkz. abpConfigService.ts'in tüm hataları anonim fallback'e çevirmesi).
        private const string ApplicationConfigurationApiPath = "/api/abp/application-configuration";

        private readonly ICurrentTenant _currentTenant;

        public SessionLockEnforcementMiddleware(ICurrentTenant currentTenant)
        {
            _currentTenant = currentTenant;
        }

        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            // bkz. HOST MUAFİYETİ (RequirePinSetupMiddleware İLE AYNI gerekçe) - oturum kilidi,
            // terminal başındaki personelin ekranı bırakması içindir (REST-231) ve kilit YALNIZCA
            // PIN ile açılır. Host'un PIN'i olmadığından (bkz. RequirePinSetupMiddleware muafiyeti)
            // bir kez kilitlenirse kilidi AÇAMAZ - kalıcı olarak 423'te kalırdı. React tarafında
            // "Kilitle" butonu da host'a gösterilmez; bu, o butona hiç ulaşılamasa bile geçerli
            // olan sunucu tarafı güvencesidir.
            if (_currentTenant.Id == null
                || context.Request.Path.StartsWithSegments(UnlockApiPath, StringComparison.OrdinalIgnoreCase)
                || (HttpMethods.IsGet(context.Request.Method)
                    && context.Request.Path.StartsWithSegments(PinStatusApiPath, StringComparison.OrdinalIgnoreCase))
                || (HttpMethods.IsGet(context.Request.Method)
                    && context.Request.Path.StartsWithSegments(ApplicationConfigurationApiPath, StringComparison.OrdinalIgnoreCase)))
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
