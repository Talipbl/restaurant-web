using Microsoft.AspNetCore.Http;
using Restaurant.Shared.Data;
using Restaurant.Shared.Settings;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;
using Volo.Abp.Users;

namespace Restaurant.Shared.Web.Middlewares
{
    public class CurrentOrganizationUnitFromSettingMiddleware : IMiddleware, ITransientDependency
    {
        private readonly ICurrentUser _currentUser;
        private readonly ISettingProvider _settingProvider;
        private readonly ISettingManager _settingManager;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IOrganizationUnitScopeProvider _ouScopeProvider;

        public CurrentOrganizationUnitFromSettingMiddleware(
            ICurrentUser currentUser,
            ISettingProvider settingProvider,
            ISettingManager settingManager,
            ICurrentOrganizationUnit currentOu,
            IOrganizationUnitScopeProvider ouScopeProvider)
        {
            _currentUser = currentUser;
            _settingProvider = settingProvider;
            _settingManager = settingManager;
            _currentOu = currentOu;
            _ouScopeProvider = ouScopeProvider;
        }

        public async Task InvokeAsync(HttpContext context, RequestDelegate next)
        {
            if (!_currentUser.IsAuthenticated)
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
    }
}
