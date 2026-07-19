using Restaurant.Shared.Data;
using Restaurant.Shared.Samples.Dtos;
using Restaurant.Shared.Settings;
using System.Threading.Tasks;
using Volo.Abp.Authorization;
using Volo.Abp.SettingManagement;

namespace Restaurant.Shared.Samples
{
    public class OrganizationUnitContextAppService : AppService, IOrganizationUnitContextAppService
    {
        private readonly ISettingManager _settingManager;
        private readonly IOrganizationUnitScopeProvider _ouScopeProvider;
        private readonly ICurrentOrganizationUnit _currentOu;

        public OrganizationUnitContextAppService(
            ISettingManager settingManager,
            IOrganizationUnitScopeProvider ouScopeProvider,
            ICurrentOrganizationUnit currentOu)
        {
            _settingManager = settingManager;
            _ouScopeProvider = ouScopeProvider;
            _currentOu = currentOu;
        }

        public virtual async Task<OrganizationUnitContextDto> GetAsync()
        {
            // EnsureLoadedAsync yerine burada bilinçli olarak Fetch+Commit ayrı ayrı çağrılıyor:
            // EnsureLoadedAsync'in KENDİSİ async bir metot olduğundan, içinde yaptığı commit bu
            // metodun (GetAsync'in) devamına yansımaz (bkz. OrganizationUnitScopeProvider XML doc).
            // Fetch+Commit'i doğrudan burada, kendi senkron akışımızda yapınca hemen altındaki
            // AccessibleOrganizationUnitIds okuması güncel veriyi görür.
            if (!_ouScopeProvider.IsLoaded)
            {
                var ids = await _ouScopeProvider.FetchAccessibleOrganizationUnitIdsAsync();
                _ouScopeProvider.CommitAccessibleOrganizationUnitIds(ids);
            }

            return new OrganizationUnitContextDto
            {
                CurrentOrganizationUnitId = _currentOu.Id,
                AccessibleOrganizationUnitIds = new(_ouScopeProvider.AccessibleOrganizationUnitIds)
            };
        }

        public virtual async Task SetCurrentOrganizationUnitAsync(SetCurrentOrganizationUnitDto input)
        {
            // Aynı sebeple burada da EnsureLoadedAsync yerine doğrudan Fetch+Commit kullanılıyor.
            if (!_ouScopeProvider.IsLoaded)
            {
                var ids = await _ouScopeProvider.FetchAccessibleOrganizationUnitIdsAsync();
                _ouScopeProvider.CommitAccessibleOrganizationUnitIds(ids);
            }

            if (!await _ouScopeProvider.IsAccessibleAsync(input.OrganizationUnitId))
            {
                throw new AbpAuthorizationException("OrganizationUnitId is not accessible for current user.");
            }

            // User-scoped setting
            await _settingManager.SetForCurrentUserAsync(
                SharedSettings.CurrentOrganizationUnitId,
                input.OrganizationUnitId.ToString()
            );

            // Not: AsyncLocal semantiği gereği bu değişiklik SADECE bu çağrının kendi nested
            // akışına (varsa) yayılır; aynı request içindeki SONRAKİ, ayrı bir çağrı (ör. hemen
            // ardından yapılan bir GetAsync) bunu göremeyebilir. Kalıcı/güvenilir garanti yukarıdaki
            // setting yazımıdır - middleware bir SONRAKİ istekte bunu doğru şekilde okuyacaktır.
            _currentOu.Change(input.OrganizationUnitId);
        }

        public virtual async Task ClearCurrentOrganizationUnitAsync()
        {
            await _settingManager.SetForCurrentUserAsync(
                SharedSettings.CurrentOrganizationUnitId,
                null
            );

            _currentOu.Change(null);
        }
    }
}
