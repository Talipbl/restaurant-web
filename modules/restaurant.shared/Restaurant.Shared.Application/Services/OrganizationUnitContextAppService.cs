using Microsoft.AspNetCore.Authorization;
using Restaurant.Shared.Data;
using Restaurant.Shared.Samples.Dtos;
using Restaurant.Shared.Settings;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.SettingManagement;

namespace Restaurant.Shared.Samples
{
    [Authorize]
    public class OrganizationUnitContextAppService : AppService, IOrganizationUnitContextAppService
    {
        private readonly ISettingManager _settingManager;
        private readonly IOrganizationUnitScopeProvider _ouScopeProvider;
        private readonly ICurrentOrganizationUnit _currentOu;
        private readonly IRepository<OrganizationUnit, Guid> _organizationUnitRepository;

        public OrganizationUnitContextAppService(
            ISettingManager settingManager,
            IOrganizationUnitScopeProvider ouScopeProvider,
            ICurrentOrganizationUnit currentOu,
            IRepository<OrganizationUnit, Guid> organizationUnitRepository)
        {
            _settingManager = settingManager;
            _ouScopeProvider = ouScopeProvider;
            _currentOu = currentOu;
            _organizationUnitRepository = organizationUnitRepository;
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

            var accessibleIds = _ouScopeProvider.AccessibleOrganizationUnitIds;
            var accessibleOus = accessibleIds.Any()
                ? await _organizationUnitRepository.GetListAsync(ou => accessibleIds.Contains(ou.Id))
                : new List<OrganizationUnit>();

            var currentOu = _currentOu.Id.HasValue
                ? accessibleOus.FirstOrDefault(ou => ou.Id == _currentOu.Id.Value)
                : null;

            return new OrganizationUnitContextDto
            {
                CurrentOrganizationUnitId = _currentOu.Id,
                CurrentOrganizationUnitDisplayName = currentOu?.DisplayName,
                AccessibleOrganizationUnitIds = new(accessibleIds),
                AccessibleOrganizationUnits = accessibleOus
                    .OrderBy(ou => ou.DisplayName)
                    .Select(ou => new OrganizationUnitLookupDto { Id = ou.Id, DisplayName = ou.DisplayName })
                    .ToList()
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
