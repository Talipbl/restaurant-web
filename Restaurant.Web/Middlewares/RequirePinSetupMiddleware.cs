using Restaurant.Shared.Security;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Users;

namespace Restaurant.Shared.Web.Middlewares
{
    /// <summary>
    /// Sadece API çağrılarını (React SPA) kapsar; Razor Pages (/Account/* dahil) bu kontrolün
    /// dışındadır - login akışı hâlâ Razor Pages'te ve PIN kavramına bağımlı değil. React tarafı
    /// 428 yanıtını yakalayıp kullanıcıyı PIN kurulum ekranına yönlendirir.
    /// </summary>
    public class RequirePinSetupMiddleware : IMiddleware, ITransientDependency
    {
        private const string ApiPathPrefix = "/api";

        /// <summary>PIN durumu/kurulum uçlarının kendisi - aksi halde kullanıcı PIN'i hiç belirleyemez.</summary>
        private const string ExcludedPinApiPathPrefix = "/api/shared/user-pin";

        private const string ExcludedAppConfigApiPath = "/api/abp/application-configuration";

        /// <summary>
        /// bkz. REST-269 - PIN belirleme, onboarding wizard'ının BİR ADIMI. Wizard'ın kendi
        /// uçları bu kontrolden muaf olmazsa kullanıcı PIN adımına hiç ulaşamaz: wizard 428
        /// alır, PIN'i belirleyemez, 428 almaya devam eder. FED-160'ta yaşanan sonsuz döngünün
        /// aynısı.
        /// </summary>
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
            // bkz. HOST MUAFİYETİ - PIN, bir restoran TERMİNALİNİ hızlıca kilitleyip açmak için
            // vardır (REST-230/231); host'un ne şubesi ne terminali vardır, dolayısıyla PIN kavramı
            // host için tanımsızdır. Muafiyet OLMADAN host, giriş yapar yapmaz her /api çağrısında
            // 428 alır ve React'te /set-pin ekranına kilitlenir - yani host uygulamayı HİÇ
            // kullanamaz (canlıda doğrulandı). React tarafında da simetrik bir atlama var
            // (requirePinGuard) - ikisi ayrı zorlama noktasıdır, ikisi de gereklidir.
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
                context.Response.StatusCode = StatusCodes.Status428PreconditionRequired;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync("{\"error\":\"PIN_REQUIRED\"}");
                return;
            }

            await next(context);
        }
    }
}
