using Microsoft.AspNetCore.Mvc.Abstractions;
using Restaurant.Shared.Security;
using Volo.Abp.DependencyInjection;

namespace Restaurant.Shared.Web.Middlewares
{
    /// <summary>
    /// bkz. REST-231 - kilitliyken açma ucu ve statik varlıklar dışında HER isteği reddeder,
    /// sunucu tarafında, sayfa bazlı if ile değil (bkz. Jira kabul kriteri).
    ///
    /// "Statik varlık" ayrımı: bu middleware UseRouting()'den SONRA çalışır, dolayısıyla
    /// context.GetEndpoint() zaten çözülmüştür. Yalnızca gerçek uygulama uçlarını (Controller
    /// action / Razor Page - ikisi de ActionDescriptor'dan türer) kapsar; statik dosya
    /// endpoint'leri ve health check gibi altyapı uçları ActionDescriptor metadata'sı TAŞIMAZ,
    /// bu yüzden dokunulmadan geçer (kilit ekranının kendi CSS/JS'i dahil).
    /// </summary>
    public class SessionLockEnforcementMiddleware : IMiddleware, ITransientDependency
    {
        private const string UnlockApiPath = "/api/shared/session-lock/unlock";
        // SPA başlangıcında route guard bu endpoint'ten PIN kurulum durumunu okur. Kilitli
        // kullanıcı için bu küçük, salt-okunur bilgi erişilebilir olmazsa protected layout
        // hiç render edilmez ve kullanıcının kilidi açacağı overlay de gösterilemez.
        private const string PinStatusApiPath = "/api/shared/user-pin/status";

        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            if (context.Request.Path.StartsWithSegments(UnlockApiPath, StringComparison.OrdinalIgnoreCase)
                || (HttpMethods.IsGet(context.Request.Method)
                    && context.Request.Path.StartsWithSegments(PinStatusApiPath, StringComparison.OrdinalIgnoreCase)))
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
