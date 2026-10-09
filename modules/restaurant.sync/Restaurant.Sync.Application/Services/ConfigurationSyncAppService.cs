using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Configuration;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Protocol;
using Restaurant.Sync.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.FeatureManagement;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;

namespace Restaurant.Sync.Application.Services
{
    /// <summary>
    /// Aktif kutuya yapılandırma anlık görüntüsü veren servis.
    ///
    /// <para>
    /// <b>Neden ayrı kanal:</b> başlangıç paketi yalnız aktivasyonda koşar. Bu kanal olmasaydı
    /// aktif kutuda merkezî bir ayar değişikliği ("negatif stok izni", "azami PIN denemesi",
    /// "iş günü başlangıç saati") şubeye hiç ulaşmaz, şube eski kuralla satardı.
    /// </para>
    ///
    /// <para>
    /// <b>Kapsam başlangıç paketiyle AYNI kümedir</b> ve tek bir yerden okunur
    /// (<see cref="ConfigurationSyncConsts.SettingNamePrefixes"/>). İki küme ayrışsaydı,
    /// aktivasyondan sonraki ilk senkron paketle gelmiş bir ayarı "fazlalık" sayıp silerdi.
    /// </para>
    /// </summary>
    public class ConfigurationSyncAppService : AppService, IConfigurationSyncAppService
    {
        private readonly IRepository<BranchBox, Guid> _boxRepository;
        private readonly BranchBoxManager _boxManager;
        private readonly IRepository<Setting, Guid> _settingRepository;
        private readonly IRepository<FeatureValue, Guid> _featureRepository;
        private readonly IRepository<BranchSecuritySettings, Guid> _branchSecurityRepository;
        private readonly IRepository<BranchDaySettings, Guid> _branchDayRepository;
        private readonly IDataFilter _dataFilter;
        private readonly ICurrentTenant _currentTenant;
        private readonly BranchBoxChannelHealthManager _channelHealthManager;
        private readonly IOptions<SyncProtocolOptions> _protocolOptions;

        private SyncProtocolRange ProtocolRange =>
            _protocolOptions.Value.Get(SyncProtocolChannel.Configuration);

        public ConfigurationSyncAppService(
            IRepository<BranchBox, Guid> boxRepository,
            BranchBoxManager boxManager,
            IRepository<Setting, Guid> settingRepository,
            IRepository<FeatureValue, Guid> featureRepository,
            IRepository<BranchSecuritySettings, Guid> branchSecurityRepository,
            IRepository<BranchDaySettings, Guid> branchDayRepository,
            IDataFilter dataFilter,
            ICurrentTenant currentTenant,
            BranchBoxChannelHealthManager channelHealthManager,
            IOptions<SyncProtocolOptions> protocolOptions)
        {
            _channelHealthManager = channelHealthManager;
            _protocolOptions = protocolOptions;
            _boxRepository = boxRepository;
            _boxManager = boxManager;
            _settingRepository = settingRepository;
            _featureRepository = featureRepository;
            _branchSecurityRepository = branchSecurityRepository;
            _branchDayRepository = branchDayRepository;
            _dataFilter = dataFilter;
            _currentTenant = currentTenant;
        }

        /// <summary>
        /// Kutu tanınmıyorsa veya iptal edilmişse istisna DEĞİL, boş bir snapshot döner: kutu
        /// "ulaşamıyorum" ile "tanınmıyorum" durumlarını ayırt edebilmelidir (katalog ve kimlik
        /// kanallarıyla aynı sözleşme, bkz. ADR.md → revoke).
        /// </summary>
        [AllowAnonymous]
        public async Task<ConfigurationSnapshotDto> GetConfigurationAsync(ConfigurationSyncRequestDto input)
        {
            // Sözleşme sürümü kimlik doğrulamasından ÖNCE bakılır: anlaşamadığımız bir kutuya
            // yapılandırma üretmenin anlamı yok ve sırrı doğrulamak da gerekmez.
            if (!ProtocolRange.Accepts(input.ProtocolVersion))
            {
                return NotAccepted(isRevoked: false, ProtocolRange.Current);
            }

            // Kutu isteği hiçbir şube bağlamı taşımaz; kaydı bulmak için şube filtresi kapatılır.
            using (_dataFilter.Disable<IMultiOrganizationUnit>())
            {
                var box = await _boxRepository.FindAsync(input.BoxId);

                if (box == null)
                {
                    return NotAccepted(isRevoked: false, input.ProtocolVersion);
                }

                if (box.Status == BranchBoxStatus.Revoked)
                {
                    return NotAccepted(isRevoked: true, input.ProtocolVersion);
                }

                // Seviye Active (varsayılan): bu kanal AKTİF kutunun sorunudur. Aktivasyondan
                // önceki yapılandırma başlangıç paketiyle iner.
                if (!await _boxManager.ValidateCredentialAsync(input.BoxId, input.Credential))
                {
                    return NotAccepted(isRevoked: false, input.ProtocolVersion);
                }

                // Kiracı kutunun KAYDINDAN gelir; istekte taşınsaydı çalınmış bir sır başka
                // kiracının yapılandırmasını açardı.
                using (_currentTenant.Change(box.TenantId))
                {
                    var snapshot = await BuildSnapshotAsync(
                        box.TenantId, box.OrganizationUnitId, input.KnownHash, input.ProtocolVersion);

                    // Sunulan özet kanalın HEDEFİdir. Kutunun "elimde şu var"
                    // dediği özet ancak bununla karşılaştırılınca anlam kazanır; hedefi kutudan
                    // almak, geride kalmış bir kutunun kendini güncel ilan etmesine izin verirdi.
                    if (snapshot.IsEnabled)
                    {
                        await _channelHealthManager.RecordServedTargetAsync(
                            box, BranchBoxChannel.Configuration, snapshot.Hash);
                    }

                    return snapshot;
                }
            }
        }

        private async Task<ConfigurationSnapshotDto> BuildSnapshotAsync(
            Guid? tenantId, Guid organizationUnitId, string? knownHash, int boxProtocolVersion)
        {
            var snapshot = new ConfigurationSnapshotDto
            {
                Accepted = true,
                IsRevoked = false,
                // Yanıt kutunun sürümüyle verilir: kutu özeti kendi sürümüyle yeniden hesaplar.
                ProtocolVersion = boxProtocolVersion,
                ServerTime = Clock.Now,
                Version = Clock.Now
            };

            // Bayrak kapalıysa gövde HİÇ üretilmez: kapalı bir kanalın veri okuması da olmamalı.
            // Kutu bunu hata değil "kanal kapalı" olarak işler ve uzun aralıkla yoklamaya döner.
            snapshot.IsEnabled = await SettingProvider.IsTrueAsync(SyncSettings.ConfigurationSyncEnabled);

            if (!snapshot.IsEnabled)
            {
                return snapshot;
            }

            var settings = await LoadSettingsAsync(tenantId);
            var features = await LoadFeaturesAsync(tenantId);
            var branchSecurity = await LoadBranchSecurityAsync(organizationUnitId);
            var branchDay = await LoadBranchDayAsync(organizationUnitId);

            snapshot.Hash = ConfigurationSnapshotHasher.Compute(
                settings, features, branchSecurity, branchDay, boxProtocolVersion);

            // Kutunun elindeki özet aynıysa gövdeyi doldurmuyoruz. Yapılandırma nadiren değişir;
            // her turda tam gövde göndermek şube hattını boşuna yorar. "Değişmedi" ile
            // "yapılandırma yok" ayrımını IsUnchanged taşır.
            if (!string.IsNullOrEmpty(knownHash) &&
                string.Equals(knownHash, snapshot.Hash, StringComparison.Ordinal))
            {
                snapshot.IsUnchanged = true;

                return snapshot;
            }

            snapshot.Settings = settings;
            snapshot.Features = features;
            snapshot.BranchSecurity = branchSecurity;
            snapshot.BranchDay = branchDay;

            return snapshot;
        }

        /* ========================================
         * YÜKLEYİCİLER
         * ======================================== */

        /// <summary>
        /// Kiracı düzeyi ayarlar. Ön ek süzgeci kapsam kararının TEK yeridir: kiracı ayarları
        /// arasında sır olabilir (ör. e-posta parolası) ve çalınan bir kutu onları taşımamalı.
        /// Süzgeç sorguda değil bellekte uygulanıyor çünkü ön ek listesi tek bir sabitten
        /// geliyor; satır sayısı birkaç düzinedir.
        /// </summary>
        private async Task<List<ConfigurationSettingDto>> LoadSettingsAsync(Guid? tenantId)
        {
            var key = tenantId?.ToString();
            var query = await _settingRepository.GetQueryableAsync();

            var rows = await AsyncExecuter.ToListAsync(
                query.Where(x => x.ProviderName == ConfigurationSyncConsts.TenantProviderName
                                 && x.ProviderKey == key));

            return rows
                .Where(x => ConfigurationSyncConsts.IsInScope(x.Name))
                .Select(x => new ConfigurationSettingDto { Name = x.Name, Value = x.Value })
                .OrderBy(x => x.Name, StringComparer.Ordinal)
                .ToList();
        }

        private async Task<List<ConfigurationFeatureDto>> LoadFeaturesAsync(Guid? tenantId)
        {
            var key = tenantId?.ToString();
            var query = await _featureRepository.GetQueryableAsync();

            var rows = await AsyncExecuter.ToListAsync(
                query.Where(x => x.ProviderName == ConfigurationSyncConsts.TenantProviderName
                                 && x.ProviderKey == key));

            return rows
                .Select(x => new ConfigurationFeatureDto { Name = x.Name, Value = x.Value })
                .OrderBy(x => x.Name, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>
        /// Şube güvenlik ayarı. <c>BranchSecuritySettings</c>'in birincil anahtarı ŞUBE
        /// KİMLİĞİNİN KENDİSİDİR ve tip <c>IMultiOrganizationUnit</c> taşımaz — şube daraltması
        /// elle, <c>Id</c> üzerinden yapılır.
        /// </summary>
        private async Task<ConfigurationBranchSecurityDto?> LoadBranchSecurityAsync(Guid organizationUnitId)
        {
            var row = await _branchSecurityRepository.FindAsync(organizationUnitId);

            return row == null
                ? null
                : new ConfigurationBranchSecurityDto
                {
                    InactivityLockTimeoutMinutes = row.InactivityLockTimeoutMinutes
                };
        }

        private async Task<ConfigurationBranchDayDto?> LoadBranchDayAsync(Guid organizationUnitId)
        {
            var row = await _branchDayRepository.FindAsync(organizationUnitId);

            return row == null
                ? null
                : new ConfigurationBranchDayDto { DayStartHour = row.DayStartHour };
        }

        /// <summary>
        /// Reddedilen istek. Aralık dışı retde <see cref="ConfigurationSnapshotDto.ProtocolVersion"/>
        /// BULUTUN sürümüdür: kutu kendi sürümüyle karşılaştırıp "ben eskiyim" sonucunu çıkarabilmeli.
        /// Diğer retlerde kutunun kendi sürümüdür; kutu "tanınmıyorum"u sürüm uyuşmazlığı sanmaz.
        /// </summary>
        private ConfigurationSnapshotDto NotAccepted(bool isRevoked, int protocolVersion)
        {
            return new ConfigurationSnapshotDto
            {
                Accepted = false,
                IsRevoked = isRevoked,
                IsEnabled = false,
                ProtocolVersion = protocolVersion,
                ServerTime = Clock.Now,
                Version = default,
                IsUnchanged = false,
                Hash = string.Empty
            };
        }
    }
}
