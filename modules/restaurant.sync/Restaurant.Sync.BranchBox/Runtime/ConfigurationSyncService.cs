using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Identity;
using Restaurant.Shared.Data;
using Restaurant.Sync.Configuration;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Runtime
{
    /// <summary>
    /// Bir yapılandırma senkron turunu baştan sona yürüten servis.
    ///
    /// <para>
    /// Akış: uygulanmış özeti oku → snapshot iste → ATOMİK uygula → özeti doğrula → watermark'ı
    /// ilerlet. Watermark yalnız commit'ten SONRA ilerler; yoksa yarım uygulanmış yapılandırmayla
    /// kutu kendini güncel sayardı.
    /// </para>
    ///
    /// <para>
    /// <b>Sayfalama, boşluk algılama ve tam yeniden eşitleme yoktur:</b> her tur TAM yapılandırmayı
    /// taşır (gerekçesi <see cref="ConfigurationSnapshotDto"/>'da).
    /// </para>
    /// </summary>
    public class ConfigurationSyncService : ISingletonDependency
    {
        private readonly SemaphoreSlim _executionLock = new(1, 1);
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ConfigurationSyncOptions _options;
        private readonly IBranchBoxIdentityStore _identityStore;
        private readonly IClock _clock;
        private readonly DownstreamChannelStatus _channelStatus;
        private readonly IBranchBoxSoftwareVersionProvider _softwareVersion;

        public ILogger<ConfigurationSyncService> Logger { get; set; }

        public ConfigurationSyncService(
            IServiceScopeFactory scopeFactory,
            IOptions<ConfigurationSyncOptions> options,
            IBranchBoxIdentityStore identityStore,
            IClock clock,
            DownstreamChannelStatus channelStatus,
            IBranchBoxSoftwareVersionProvider softwareVersion)
        {
            _scopeFactory = scopeFactory;
            _options = options.Value;
            _identityStore = identityStore;
            _clock = clock;
            _channelStatus = channelStatus;
            _softwareVersion = softwareVersion;

            Logger = NullLogger<ConfigurationSyncService>.Instance;
        }

        public async Task<ConfigurationSyncResult> RunOnceAsync(CancellationToken cancellationToken = default)
        {
            await _executionLock.WaitAsync(cancellationToken);

            try
            {
                return await RunExclusiveAsync(cancellationToken);
            }
            finally
            {
                _executionLock.Release();
            }
        }

        private async Task<ConfigurationSyncResult> RunExclusiveAsync(CancellationToken cancellationToken)
        {
            if (!_options.IsConfigured)
            {
                return ConfigurationSyncResult.NotConfigured();
            }

            var identity = await _identityStore.ReadAsync(cancellationToken);
            if (identity == null)
            {
                return ConfigurationSyncResult.NotConfigured();
            }

            if (identity.IsRevoked)
            {
                return ConfigurationSyncResult.Rejected(isRevoked: true);
            }

            var knownHash = await ReadAppliedHashAsync();

            ConfigurationSnapshotDto snapshot;

            try
            {
                snapshot = await FetchAsync(knownHash, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Bulut erişilemez: bu ÇEVRİMDIŞI olmaktır, bozuk olmak değil. Kutu elindeki
                // yapılandırmayla satmaya devam eder.
                await RecordFailureAsync(ex.Message);
                Logger.LogWarning(ex, "Yapılandırma senkronu başarısız oldu.");

                return ConfigurationSyncResult.Failed(ex.Message);
            }

            if (!snapshot.Accepted)
            {
                return await HandleNotAcceptedAsync(snapshot, cancellationToken);
            }

            _channelStatus.ClearBoxOutdated(BranchBoxChannel.Configuration);

            if (!snapshot.IsEnabled)
            {
                // Kanal kiracıda kapalı. Bu bir HATA DEĞİL: bayrak varsayılan kapalı gelir ve
                // kapalıyken kutu elindeki yapılandırmayla çalışır. Sayaç artırılmaz, aksi hâlde
                // kapalı kanal zamanla "arızalı" görünürdü.
                Logger.LogDebug("Yapılandırma kanalı bu kiracıda kapalı; uygulanacak bir şey yok.");

                // Aktivasyondan önce biriken hata (kutu henüz Active değilken
                // "Kutu tanınmadı") burada temizlenmezse kapalı kanal sonsuza dek arızalı kalır.
                await ClearFailureAsync();

                return ConfigurationSyncResult.Disabled();
            }

            if (snapshot.IsUnchanged)
            {
                await RecordUnchangedAsync();

                return ConfigurationSyncResult.Unchanged();
            }

            // Uygulama, özet doğrulaması ve watermark AYNI iş biriminde: biri olup diğeri
            // olmazsa kutu yanlış bir "elimdeki sürüm" bilgisiyle kalır.
            var applied = await ApplyAndAdvanceAsync(snapshot, cancellationToken);

            if (applied < 0)
            {
                return ConfigurationSyncResult.Failed("Özet uyuşmazlığı");
            }

            return ConfigurationSyncResult.Succeeded(applied);
        }

        private async Task<ConfigurationSyncResult> HandleNotAcceptedAsync(
            ConfigurationSnapshotDto snapshot, CancellationToken cancellationToken)
        {
            if (snapshot.IsRevoked)
            {
                await _identityStore.MarkRevokedAsync(_clock.Now, cancellationToken);
            }

            // Sözleşme uyuşmazlığını "tanınmıyorum"dan ayırıyoruz: birincisi kutunun yazılım
            // sürümünün eskidiğini söyler ve çözümü güncellemedir; ikincisi bir kimlik sorunudur.
            var isProtocolMismatch =
                !snapshot.IsRevoked &&
                snapshot.ProtocolVersion != ConfigurationSyncConsts.ProtocolVersion;

            // Bulut kutunun sürümünden yeni bir protokol bildirip kutuyu reddettiyse çözüm kutu
            // yazılımını güncellemektir.
            var isBoxOutdated = isProtocolMismatch &&
                snapshot.ProtocolVersion > ConfigurationSyncConsts.ProtocolVersion;

            var reason = snapshot.IsRevoked
                ? "Kutu iptal edilmiş"
                : isProtocolMismatch
                    ? $"Sözleşme sürümü uyuşmuyor (kutu {ConfigurationSyncConsts.ProtocolVersion}, bulut {snapshot.ProtocolVersion})"
                    : "Kutu tanınmadı";

            if (isBoxOutdated)
            {
                reason += "; kutu yazılımı güncellenmeli";
                _channelStatus.SetBoxOutdated(BranchBoxChannel.Configuration, snapshot.ProtocolVersion);
            }

            await RecordFailureAsync(reason);
            Logger.LogError("Yapılandırma senkronu reddedildi: {Reason}", reason);

            return ConfigurationSyncResult.Rejected(snapshot.IsRevoked, isProtocolMismatch, reason, isBoxOutdated);
        }

        private async Task<ConfigurationSnapshotDto> FetchAsync(
            string? knownHash, CancellationToken cancellationToken)
        {
            using var scope = _scopeFactory.CreateScope();
            var client = scope.ServiceProvider.GetRequiredService<IConfigurationSyncClient>();

            return await client.FetchAsync(knownHash, cancellationToken);
        }

        /// <summary>
        /// Uygular, özeti YERELDE yeniden hesaplar ve ancak tutarsa watermark'ı ilerletir.
        ///
        /// <para>
        /// Özet bozulmuş ya da kırpılmış gövdeyi yakalar; uyuşmazlıkta istisna atılır, iş birimi geri
        /// alınır ve sonraki tur tam gövdeyi yeniden çeker.
        /// </para>
        ///
        /// <para>
        /// <b>Geri alma önbelleği kapsamaz:</b> <c>SetAsync</c> önbellek girdisini hemen düşürür. Bu
        /// zararsızdır, sonraki okuma önbelleği veritabanındaki doğru değerle doldurur.
        /// </para>
        ///
        /// <para>
        /// <b>Not:</b> test host'larında transaction kapalı olduğu için geri alma testle kanıtlanmaz
        /// (<c>docs/pitfalls.md</c> → "İş birimi, transaction ve arka plan işleri").
        /// </para>
        /// </summary>
        private async Task<int> ApplyAndAdvanceAsync(
            ConfigurationSnapshotDto snapshot, CancellationToken cancellationToken)
        {
            try
            {
                return await InScopeAsync(async provider =>
                {
                    var applier = provider.GetRequiredService<IConfigurationSnapshotApplier>();
                    var clock = provider.GetRequiredService<IClock>();
                    var state = await GetOrCreateStateAsync(provider);

                    var applied = await applier.ApplyAsync(snapshot, cancellationToken);

                    // Gelen DTO'yu yeniden hash'lemek taşıma bütünlüğünü doğrular ama yazma
                    // sonucunu doğrulamaz. Kalıcı kayıtlar aynı transaction içinde yeniden
                    // okunur; applier bir alanı atlarsa watermark ilerlemez.
                    var persisted = await applier.ReadPersistedAsync(cancellationToken);
                    var localHash = ConfigurationSnapshotHasher.Compute(persisted);

                    if (!string.Equals(localHash, snapshot.Hash, StringComparison.Ordinal))
                    {
                        throw new BusinessException(SyncErrorCodes.ConfigurationHashMismatch)
                            .WithData("Expected", snapshot.Hash)
                            .WithData("Actual", localHash);
                    }

                    state.RecordSuccess(clock.Now, snapshot.Version, localHash);
                    state.RecordSoftwareVersion(_softwareVersion.Version);

                    var repository = provider.GetRequiredService<IRepository<ConfigurationSyncState, Guid>>();
                    await repository.UpdateAsync(state, autoSave: true);

                    return applied;
                });
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await RecordFailureAsync(ex.Message);
                Logger.LogError(ex, "Yapılandırma uygulanamadı; watermark ilerletilmedi.");

                return -1;
            }
        }

        private async Task<string?> ReadAppliedHashAsync()
        {
            return await InScopeAsync(async provider =>
            {
                var state = await FindStateAsync(provider);

                // Kutunun yazılım sürümü değiştiyse "bilinen özet yok" gider: bulut tam gövdeyi gönderir,
                // "değişmedi" kısayoluna girilmez.
                return state == null || state.IsSoftwareVersionChanged(_softwareVersion.Version)
                    ? null
                    : state.AppliedHash;
            });
        }

        private async Task RecordUnchangedAsync()
        {
            await InScopeAsync(async provider =>
            {
                var clock = provider.GetRequiredService<IClock>();
                var state = await GetOrCreateStateAsync(provider);

                state.RecordUnchanged(clock.Now);

                var repository = provider.GetRequiredService<IRepository<ConfigurationSyncState, Guid>>();
                await repository.UpdateAsync(state, autoSave: true);

                return true;
            });
        }

        private async Task ClearFailureAsync()
        {
            await InScopeAsync(async provider =>
            {
                var state = await FindStateAsync(provider);

                if (state == null || !state.ClearFailure())
                {
                    return false;
                }

                var repository = provider.GetRequiredService<IRepository<ConfigurationSyncState, Guid>>();
                await repository.UpdateAsync(state, autoSave: true);

                return true;
            });
        }

        private async Task RecordFailureAsync(string error)
        {
            await InScopeAsync(async provider =>
            {
                var clock = provider.GetRequiredService<IClock>();
                var state = await GetOrCreateStateAsync(provider);

                state.RecordFailure(clock.Now, error);

                var repository = provider.GetRequiredService<IRepository<ConfigurationSyncState, Guid>>();
                await repository.UpdateAsync(state, autoSave: true);

                return true;
            });
        }

        private async Task<ConfigurationSyncState?> FindStateAsync(IServiceProvider provider)
        {
            var repository = provider.GetRequiredService<IRepository<ConfigurationSyncState, Guid>>();
            var query = await repository.GetQueryableAsync();

            return query.FirstOrDefault(x => x.OrganizationUnitId == _options.OrganizationUnitId);
        }

        private async Task<ConfigurationSyncState> GetOrCreateStateAsync(IServiceProvider provider)
        {
            var existing = await FindStateAsync(provider);

            if (existing != null)
            {
                return existing;
            }

            var repository = provider.GetRequiredService<IRepository<ConfigurationSyncState, Guid>>();
            var created = new ConfigurationSyncState(Guid.NewGuid(), _options.OrganizationUnitId);

            return await repository.InsertAsync(created, autoSave: true);
        }

        /// <summary>
        /// Her iş birimi kendi kapsamında ve kutunun kiracı/şube bağlamında koşar: senkron bir
        /// HTTP isteğinin içinde değildir ve o bağlamı kuran başka kimse yoktur (bkz. CLAUDE.md →
        /// arka plan worker'ında repository okuması bağlam ister).
        /// </summary>
        private async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
        {
            using var scope = _scopeFactory.CreateScope();
            var provider = scope.ServiceProvider;

            var currentTenant = provider.GetRequiredService<ICurrentTenant>();
            var currentOu = provider.GetRequiredService<ICurrentOrganizationUnit>();
            var uowManager = provider.GetRequiredService<IUnitOfWorkManager>();

            using (currentTenant.Change(_options.TenantId))
            {
                currentOu.Change(_options.OrganizationUnitId);

                // Uygulama ile sürüm ilerletme tek transaction'da (bkz. CatalogSyncService.InScopeAsync).
                using var uow = uowManager.Begin(requiresNew: true, isTransactional: true);

                var result = await action(provider);

                await uow.CompleteAsync();

                return result;
            }
        }
    }

    /// <summary>Bir yapılandırma turunun sonucu; döngü beklemesini buna göre ayarlar.</summary>
    public class ConfigurationSyncResult
    {
        public bool IsConfigured { get; private init; } = true;

        public bool IsSuccess { get; private init; }

        /// <summary>Kanal kiracıda kapalı; hata değildir, uzun aralıkla yoklanır.</summary>
        public bool IsDisabled { get; private init; }

        /// <summary>Bulut "değişmedi" dedi; gövde hiç taşınmadı.</summary>
        public bool IsUnchanged { get; private init; }

        public bool IsRevoked { get; private init; }

        /// <summary>Kutunun yazılım sürümü bulutun sözleşmesini anlamıyor; çözüm güncellemedir.</summary>
        public bool IsProtocolMismatch { get; private init; }

        /// <summary>Bulut kutunun sürümünden yeni bir protokol konuşuyor; çözüm kutu yazılımını güncellemektir.</summary>
        public bool IsBoxOutdated { get; private init; }

        public string? ErrorCode => IsBoxOutdated ? SyncErrorCodes.ProtocolBoxOutdated : null;

        public int AppliedRecordCount { get; private init; }

        public string? Error { get; private init; }

        public static ConfigurationSyncResult NotConfigured() => new() { IsConfigured = false };

        public static ConfigurationSyncResult Succeeded(int applied) =>
            new() { IsSuccess = true, AppliedRecordCount = applied };

        public static ConfigurationSyncResult Unchanged() =>
            new() { IsSuccess = true, IsUnchanged = true };

        public static ConfigurationSyncResult Disabled() =>
            new() { IsSuccess = true, IsDisabled = true };

        public static ConfigurationSyncResult Failed(string error) => new() { Error = error };

        public static ConfigurationSyncResult Rejected(
            bool isRevoked, bool isProtocolMismatch = false, string? error = null, bool isBoxOutdated = false) =>
            new()
            {
                IsRevoked = isRevoked,
                IsProtocolMismatch = isProtocolMismatch,
                IsBoxOutdated = isBoxOutdated,
                Error = error ?? (isRevoked ? "Kutu iptal edilmiş" : "Kutu tanınmadı")
            };
    }
}
