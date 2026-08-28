using Restaurant.Shared.Data;
using Restaurant.Shared.Settings;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;
using Volo.Abp.Users;

namespace Restaurant.Shared.Web.Middlewares
{
    /// <summary>
    /// Web UI (toolbar şube değiştirici) kalıcı bir kullanıcı ayarı üzerinden çalışır; saf API
    /// çağıranlar (entegrasyonlar, servis hesapları) ise tek bir isteğin hangi şube için
    /// olduğunu açıkça belirtmek isteyebilir. Bunun için X-OrganizationUnitId header'ı
    /// desteklenir: header varsa (ve erişilebilirse) o istek için ayarın önüne geçer, kalıcı
    /// ayarı DEĞİŞTİRMEZ.
    ///
    /// Header yoksa davranış çağıranın kimlik doğrulama biçimine göre ayrılır:
    /// - Çerez (web UI) ile gelen isteklerde eskisi gibi kalıcı ayardan devam edilir.
    /// - Bearer token ile gelen saf API çağrılarında ayar HİÇ kullanılmaz - aksi halde API'nin
    ///   davranışı, o kullanıcı kimliğinin en son web arayüzünde hangi şubeyi seçtiği gibi gizli/
    ///   kestirilemez bir state'e bağlı kalırdı. Header verilmemişse OU belirsiz (null) bırakılır;
    ///   buna ihtiyaç duyan uçlar zaten CurrentNotSelected ile bunu açıkça talep eder.
    /// </summary>
    public class CurrentOrganizationUnitMiddleware : IMiddleware, ITransientDependency
    {
        public const string HeaderName = "X-OrganizationUnitId";
        private const string AuthorizationHeaderName = "Authorization";
        private const string BearerScheme = "Bearer ";

        private const string ApplicationConfigurationApiPath = "/api/abp/application-configuration";

        private readonly ICurrentUser _currentUser;
        private readonly ICurrentTenant _currentTenant;
        private readonly ISettingProvider _settingProvider;
        private readonly ISettingManager _settingManager;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IOrganizationUnitScopeProvider _ouScopeProvider;

        public CurrentOrganizationUnitMiddleware(
            ICurrentUser currentUser,
            ICurrentTenant currentTenant,
            ISettingProvider settingProvider,
            ISettingManager settingManager,
            ICurrentOrganizationUnit currentOu,
            IOrganizationUnitScopeProvider ouScopeProvider)
        {
            _currentUser = currentUser;
            _currentTenant = currentTenant;
            _settingProvider = settingProvider;
            _settingManager = settingManager;
            _currentOu = currentOu;
            _ouScopeProvider = ouScopeProvider;
        }

        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            // bkz. HOST MUAFİYETİ (RequirePinSetupMiddleware İLE AYNI gerekçe) - OrganizationUnit
            // (şube) kiracıya ait bir kavramdır; host'un hiç şubesi YOKTUR. Muafiyet olmadan her
            // host isteğinde erişilebilir şube kümesi boşuna sorgulanır ve host bağlamına anlamsız
            // bir OU state'i işlenir. TenantQuotaUsageAppService gibi host servisleri kiracı
            // bağlamına KENDİ CurrentTenant.Change'leriyle girer - bu middleware'e ihtiyaç duymaz.
            if (!_currentUser.IsAuthenticated
                || _currentTenant.Id == null
                || (HttpMethods.IsGet(context.Request.Method)
                    && context.Request.Path.StartsWithSegments(ApplicationConfigurationApiPath, StringComparison.OrdinalIgnoreCase)))
            {
                await next(context);
                return;
            }

            // preload accessible OU ids for DbContext query filter.
            // Fetch (async) + Commit (senkron) bilinçli olarak ayrı: EnsureLoadedAsync'in kendi
            // içindeki commit, bu metodu (InvokeAsync'i) çağırana asla yansımaz (.NET AsyncLocal
            // semantiği). Commit'in next(context) ile devam eden request'in GERİ KALANINA doğru
            // yayılması için burada, middleware'in KENDİ senkron akışında yapılması gerekiyor.
            var accessibleOuIds = await _ouScopeProvider.FetchAccessibleOrganizationUnitIdsAsync();
            _ouScopeProvider.CommitAccessibleOrganizationUnitIds(accessibleOuIds);

            // 1) İstek açıkça bir şube belirtmişse (API senaryosu) o kazanır - sadece bu istek
            // için geçerlidir, kalıcı kullanıcı ayarını etkilemez.
            if (context.Request.Headers.TryGetValue(HeaderName, out var headerValues) && headerValues.Count > 0)
            {
                if (!Guid.TryParse(headerValues[0], out var headerOuId))
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    await context.Response.WriteAsync($"Invalid {HeaderName} header value.");
                    return;
                }

                if (!await _ouScopeProvider.IsAccessibleAsync(headerOuId))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    await context.Response.WriteAsync("OrganizationUnitId is not accessible for current user.");
                    return;
                }

                _currentOu.Change(headerOuId);
                await next(context);
                return;
            }

            // 2) Header yoksa: Bearer token ile gelen saf API çağrıları için ayar hiç
            // kullanılmaz - OU belirsiz kalır, tek OU otomatik-seçimi de dahil hiçbir gizli
            // varsayım/side-effect uygulanmaz. Sadece çerez (web UI) istekleri ayardan devam eder.
            if (IsTokenBasedRequest(context))
            {
                _currentOu.Change(null);
                await next(context);
                return;
            }

            var value = await _settingProvider.GetOrNullAsync(SharedSettings.CurrentOrganizationUnitId);

            if (Guid.TryParse(value, out var ouId))
            {
                // Güvenlik: setting bozulmuş olabilir; erişilebilir mi kontrol edelim.
                if (await _ouScopeProvider.IsAccessibleAsync(ouId))
                {
                    _currentOu.Change(ouId);
                }
                else
                {
                    // Erişilemiyorsa sadece bu istek için değil, kalıcı olarak da temizle -
                    // aksi halde kullanıcı her istekte aynı geçersiz OU'ya çarpıp null'a düşer ve
                    // toolbar'da hep "seçim yapılmadı" görür, oysa setting'in kendisi hâlâ eski
                    // (artık erişilemeyen) OU'yu tutmaya devam eder.
                    _currentOu.Change(null);
                    await _settingManager.SetForCurrentUserAsync(SharedSettings.CurrentOrganizationUnitId, null);
                }
            }
            else if (accessibleOuIds.Count == 1)
            {
                // Kullanıcının erişebildiği tek bir OU varsa, hiç sormadan otomatik seç ve kalıcı
                // olarak yaz - böylece sonraki isteklerde de (ve toolbar'da) doğrudan görünür.
                var onlyOuId = accessibleOuIds.Single();
                _currentOu.Change(onlyOuId);
                await _settingManager.SetForCurrentUserAsync(SharedSettings.CurrentOrganizationUnitId, onlyOuId.ToString());
            }
            else
            {
                _currentOu.Change(null);
            }

            await next(context);
        }

        /// <summary>
        /// Web UI'nin kendi AJAX çağrıları her zaman çerez ile kimlik doğrular ve hiçbir zaman
        /// Authorization header'ı göndermez (bkz. global-scripts.js) - bu yüzden bir Bearer
        /// şemalı Authorization header'ının varlığı, isteğin saf bir API/servis çağrısı olduğunun
        /// güvenilir bir işareti.
        /// </summary>
        private static bool IsTokenBasedRequest(HttpContext context)
        {
            return context.Request.Headers.TryGetValue(AuthorizationHeaderName, out var authHeader)
                && authHeader.Count > 0
                && authHeader[0]!.StartsWith(BearerScheme, StringComparison.OrdinalIgnoreCase);
        }
    }
}
