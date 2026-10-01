using Microsoft.Extensions.Options;
using Restaurant.Shared.Entities;
using Restaurant.Sync.Configuration;
using Restaurant.Sync.Dtos;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;
using Volo.Abp.FeatureManagement;
using Volo.Abp.SettingManagement;

namespace Restaurant.Sync.Runtime
{
    /// <summary>
    /// bkz. REST-326 - yapılandırma anlık görüntüsünü kutunun yereline uygular.
    ///
    /// <para>
    /// <b>Semantik AYNADIR, birleştirme değil:</b> snapshot'ta olmayan bir ayar kutudan SİLİNİR.
    /// Tombstone mekanizmasına ihtiyaç duyulmamasının sebebi bu — ABP zaten bir ayarı
    /// varsayılana döndürünce satırı siliyor, yani "silindi" olayı üretecek bir kayıt kalmıyor;
    /// ayna bu olayı taşımak zorunda kalmadan doğru sonucu veriyor.
    /// </para>
    ///
    /// <para>
    /// <b>Neden <c>ISettingManager</c>, neden doğrudan repository değil:</b> ABP ayarları
    /// <c>IDistributedCache</c> üzerinden okuyor. Satırları repository ile yazsaydık veritabanı
    /// doğru, kutunun DAVRANIŞI eski kalırdı — önbellek süresi dolana kadar yeni ayar hiçbir
    /// yerde görünmezdi. <c>ISettingManager.SetAsync</c> önbelleği de düşürür. Aynısı feature
    /// tarafı için <c>IFeatureManager</c>.
    /// </para>
    ///
    /// <para>
    /// <b>Ayarı silmenin yolu <c>SetAsync(name, null, ...)</c>'dır.</b>
    /// <c>ISettingManager.DeleteAsync</c> vardır ama SAĞLAYICININ TAMAMINI siler; bu kanalın
    /// kapsamı kiracı ayarlarının yalnız bir alt kümesi olduğu için (bkz.
    /// <see cref="ConfigurationSyncConsts.SettingNamePrefixes"/>) onu çağırmak kapsam dışı
    /// ayarları da silerdi.
    /// </para>
    /// </summary>
    public class ConfigurationSnapshotApplier : IConfigurationSnapshotApplier, ITransientDependency
    {
        private readonly ISettingManager _settingManager;
        private readonly IFeatureManager _featureManager;
        private readonly IRepository<Setting, Guid> _settingRepository;
        private readonly IRepository<FeatureValue, Guid> _featureRepository;
        private readonly IRepository<BranchSecuritySettings, Guid> _branchSecurityRepository;
        private readonly IRepository<BranchDaySettings, Guid> _branchDayRepository;
        private readonly IAsyncQueryableExecuter _asyncExecuter;
        private readonly ConfigurationSyncOptions _options;

        public ConfigurationSnapshotApplier(
            ISettingManager settingManager,
            IFeatureManager featureManager,
            IRepository<Setting, Guid> settingRepository,
            IRepository<FeatureValue, Guid> featureRepository,
            IRepository<BranchSecuritySettings, Guid> branchSecurityRepository,
            IRepository<BranchDaySettings, Guid> branchDayRepository,
            IAsyncQueryableExecuter asyncExecuter,
            IOptions<ConfigurationSyncOptions> options)
        {
            _settingManager = settingManager;
            _featureManager = featureManager;
            _settingRepository = settingRepository;
            _featureRepository = featureRepository;
            _branchSecurityRepository = branchSecurityRepository;
            _branchDayRepository = branchDayRepository;
            _asyncExecuter = asyncExecuter;
            _options = options.Value;
        }

        public async Task<int> ApplyAsync(
            ConfigurationSnapshotDto snapshot, CancellationToken cancellationToken = default)
        {
            var applied = 0;

            applied += await ApplySettingsAsync(snapshot.Settings);
            applied += await ApplyFeaturesAsync(snapshot.Features);
            applied += await ApplyBranchSecurityAsync(snapshot.BranchSecurity);
            applied += await ApplyBranchDayAsync(snapshot.BranchDay);

            return applied;
        }

        public async Task<ConfigurationSnapshotDto> ReadPersistedAsync(
            CancellationToken cancellationToken = default)
        {
            var key = _options.TenantId?.ToString();
            var settingQuery = await _settingRepository.GetQueryableAsync();
            var featureQuery = await _featureRepository.GetQueryableAsync();

            var settings = await _asyncExecuter.ToListAsync(
                settingQuery
                    .Where(x => x.ProviderName == ConfigurationSyncConsts.TenantProviderName
                                && x.ProviderKey == key)
                    .Select(x => new ConfigurationSettingDto { Name = x.Name, Value = x.Value }),
                cancellationToken);

            var features = await _asyncExecuter.ToListAsync(
                featureQuery
                    .Where(x => x.ProviderName == ConfigurationSyncConsts.TenantProviderName
                                && x.ProviderKey == key)
                    .Select(x => new ConfigurationFeatureDto { Name = x.Name, Value = x.Value }),
                cancellationToken);

            var branchSecurity = await _branchSecurityRepository.FindAsync(
                _options.OrganizationUnitId, includeDetails: false, cancellationToken);
            var branchDay = await _branchDayRepository.FindAsync(
                _options.OrganizationUnitId, includeDetails: false, cancellationToken);

            return new ConfigurationSnapshotDto
            {
                Settings = settings
                    .Where(x => ConfigurationSyncConsts.IsInScope(x.Name))
                    .ToList(),
                Features = features,
                BranchSecurity = branchSecurity == null
                    ? null
                    : new ConfigurationBranchSecurityDto
                    {
                        InactivityLockTimeoutMinutes = branchSecurity.InactivityLockTimeoutMinutes
                    },
                BranchDay = branchDay == null
                    ? null
                    : new ConfigurationBranchDayDto { DayStartHour = branchDay.DayStartHour }
            };
        }

        /// <summary>
        /// Kiracı düzeyi ayarların aynası.
        ///
        /// <para>
        /// <c>forceToSet: true</c> ŞART: ABP, yazılan değer varsayılana eşitse satırı siler
        /// (bkz. CLAUDE.md). Bulutta satır VARSA kutuda da olmalı — aksi hâlde her turda
        /// "bulutta var, kutuda yok" farkı çıkar, ayna hiç yakınsamaz ve kutu sonsuza dek
        /// kendini güncel saymaz.
        /// </para>
        /// </summary>
        private async Task<int> ApplySettingsAsync(List<ConfigurationSettingDto> desired)
        {
            var key = _options.TenantId?.ToString();
            var applied = 0;

            var desiredByName = desired.ToDictionary(x => x.Name, x => x.Value, StringComparer.Ordinal);

            foreach (var pair in desiredByName)
            {
                await _settingManager.SetAsync(
                    pair.Key,
                    pair.Value,
                    ConfigurationSyncConsts.TenantProviderName,
                    key,
                    forceToSet: true);

                applied++;
            }

            foreach (var stale in await FindStaleSettingNamesAsync(key, desiredByName.Keys))
            {
                // null değer = satırı kaldır, yani ayar varsayılanına dön.
                await _settingManager.SetAsync(
                    stale, null, ConfigurationSyncConsts.TenantProviderName, key);

                applied++;
            }

            return applied;
        }

        /// <summary>
        /// Kutuda olup snapshot'ta olmayan KAPSAM İÇİ ayarlar. Kapsam dışı satırlara
        /// dokunulmaz: kanalın taşımadığı bir ayarı silmek, taşımadığı bir ayarı yazmak kadar
        /// yanlıştır.
        /// </summary>
        private async Task<List<string>> FindStaleSettingNamesAsync(
            string? providerKey, IEnumerable<string> desiredNames)
        {
            var desiredSet = desiredNames.ToHashSet(StringComparer.Ordinal);
            var query = await _settingRepository.GetQueryableAsync();

            var rows = await _asyncExecuter.ToListAsync(
                query.Where(x => x.ProviderName == ConfigurationSyncConsts.TenantProviderName
                                 && x.ProviderKey == providerKey));

            return rows
                .Select(x => x.Name)
                .Where(name => ConfigurationSyncConsts.IsInScope(name) && !desiredSet.Contains(name))
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>
        /// Feature değerlerinin aynası. Ayarlardan farkı kapsam süzgeci olmaması: feature
        /// kümesi zaten küçüktür ve tamamı davranış anahtarıdır, aralarında sır bulunmaz.
        /// </summary>
        private async Task<int> ApplyFeaturesAsync(List<ConfigurationFeatureDto> desired)
        {
            var key = _options.TenantId?.ToString();
            var applied = 0;

            var desiredByName = desired.ToDictionary(x => x.Name, x => x.Value, StringComparer.Ordinal);

            foreach (var pair in desiredByName)
            {
                await _featureManager.SetAsync(
                    pair.Key,
                    pair.Value,
                    ConfigurationSyncConsts.TenantProviderName,
                    key,
                    forceToSet: true);

                applied++;
            }

            var query = await _featureRepository.GetQueryableAsync();
            var localNames = await _asyncExecuter.ToListAsync(
                query.Where(x => x.ProviderName == ConfigurationSyncConsts.TenantProviderName
                                 && x.ProviderKey == key)
                     .Select(x => x.Name));

            foreach (var stale in localNames.Distinct(StringComparer.Ordinal)
                         .Where(name => !desiredByName.ContainsKey(name)))
            {
                await _featureManager.SetAsync(
                    stale, null, ConfigurationSyncConsts.TenantProviderName, key);

                applied++;
            }

            return applied;
        }

        /// <summary>
        /// Şube güvenlik ayarı. Anahtarı şube kimliğinin KENDİSİdir; snapshot'ta yoksa yerel
        /// satır silinir ve şube varsayılana döner (ayna semantiği).
        /// </summary>
        private async Task<int> ApplyBranchSecurityAsync(ConfigurationBranchSecurityDto? desired)
        {
            var id = _options.OrganizationUnitId;
            var existing = await _branchSecurityRepository.FindAsync(id);

            if (desired == null)
            {
                if (existing == null)
                {
                    return 0;
                }

                await _branchSecurityRepository.DeleteAsync(existing, autoSave: true);

                return 1;
            }

            if (existing == null)
            {
                await _branchSecurityRepository.InsertAsync(
                    new BranchSecuritySettings(id, desired.InactivityLockTimeoutMinutes), autoSave: true);

                return 1;
            }

            if (existing.InactivityLockTimeoutMinutes == desired.InactivityLockTimeoutMinutes)
            {
                return 0;
            }

            existing.SetInactivityLockTimeoutMinutes(desired.InactivityLockTimeoutMinutes);
            await _branchSecurityRepository.UpdateAsync(existing, autoSave: true);

            return 1;
        }

        private async Task<int> ApplyBranchDayAsync(ConfigurationBranchDayDto? desired)
        {
            var id = _options.OrganizationUnitId;
            var existing = await _branchDayRepository.FindAsync(id);

            if (desired == null)
            {
                if (existing == null)
                {
                    return 0;
                }

                await _branchDayRepository.DeleteAsync(existing, autoSave: true);

                return 1;
            }

            if (existing == null)
            {
                await _branchDayRepository.InsertAsync(
                    new BranchDaySettings(id, desired.DayStartHour), autoSave: true);

                return 1;
            }

            if (existing.DayStartHour == desired.DayStartHour)
            {
                return 0;
            }

            existing.SetDayStartHour(desired.DayStartHour);
            await _branchDayRepository.UpdateAsync(existing, autoSave: true);

            return 1;
        }
    }
}
