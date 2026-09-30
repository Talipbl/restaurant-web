using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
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
    /// bkz. REST-326 - bir yapılandırma senkron turunu baştan sona yürüten servis.
    ///
    /// <para>
    /// Turun akışı: uygulanmış özeti oku → buluttan snapshot iste → ATOMİK uygula → özeti
    /// doğrula → watermark'ı ilerlet. Watermark yalnızca uygulama commit edildikten SONRA
    /// ilerler; yarım uygulanmış bir yapılandırmayla ilerletilseydi kutu "güncelim" der, oysa
    /// ayarların bir kısmı eski kalırdı.
    /// </para>
    ///
    /// <para>
    /// <b>Sayfalama yok, boşluk algılama yok, full-resync yok</b> — ve bu bir eksiklik değil:
    /// kanal her turda TAM yapılandırmayı taşıyor, yani her tur zaten bir full-resync. Delta
    /// olmadığı için kaçırılacak bir olay, dolayısıyla kapatılacak bir boşluk da yok
    /// (gerekçesi <see cref="ConfigurationSnapshotDto"/>'da).
    /// </para>
    /// </summary>
    public class ConfigurationSyncService : ISingletonDependency
    {
        private readonly SemaphoreSlim _executionLock = new(1, 1);
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ConfigurationSyncOptions _options;
        private readonly IBranchBoxIdentityStore _identityStore;
        private readonly IClock _clock;

        public ILogger<ConfigurationSyncService> Logger { get; set; }

        public ConfigurationSyncService(
            IServiceScopeFactory scopeFactory,
            IOptions<ConfigurationSyncOptions> options,
            IBranchBoxIdentityStore identityStore,
            IClock clock)
        {
            _scopeFactory = scopeFactory;
            _options = options.Value;
            _identityStore = identityStore;
            _clock = clock;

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

            if (!snapshot.IsEnabled)
            {
                // Kanal kiracıda kapalı. Bu bir HATA DEĞİL: bayrak varsayılan kapalı gelir ve
                // kapalıyken kutu elindeki yapılandırmayla çalışır. Sayaç artırılmaz, aksi hâlde
                // kapalı kanal zamanla "arızalı" görünürdü.
                Logger.LogDebug("Yapılandırma kanalı bu kiracıda kapalı; uygulanacak bir şey yok.");

                // bkz. REST-331 - aktivasyondan önce biriken hata (kutu henüz Active değilken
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

            var reason = snapshot.IsRevoked
                ? "Kutu iptal edilmiş"
                : isProtocolMismatch
                    ? $"Sözleşme sürümü uyuşmuyor (kutu {ConfigurationSyncConsts.ProtocolVersion}, bulut {snapshot.ProtocolVersion})"
                    : "Kutu tanınmadı";

            await RecordFailureAsync(reason);
            Logger.LogError("Yapılandırma senkronu reddedildi: {Reason}", reason);

            return ConfigurationSyncResult.Rejected(snapshot.IsRevoked, isProtocolMismatch, reason);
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
        /// Özet doğrulaması ucuz bir bütünlük kontrolüdür: aktarımda bozulmuş ya da kırpılmış
        /// bir gövde uygulanırsa kutu bunu fark eder ve kendini güncel saymaz — bir sonraki tur
        /// tam gövdeyi yeniden çeker. Uyuşmazlıkta istisna atıyoruz ki iş birimi geri alınsın
        /// ve yarım uygulama kalmasın.
        /// </para>
        ///
        /// <para>
        /// <b>Geri almanın kapsamadığı tek şey ÖNBELLEKTİR.</b> <c>ISettingManager.SetAsync</c>
        /// dağıtık önbellek girdisini yazma anında düşürür ve bu işlem transaction'a dâhil
        /// değildir; iş birimi geri alınırsa veritabanı eski hâline döner ama önbellek boşalmış
        /// olur. Sonuç zararsızdır — bir sonraki okuma önbelleği veritabanından, yani DOĞRU
        /// değerle yeniden doldurur. Tehlikeli olan ters yön (önbellekte yeni, veritabanında
        /// eski) bu sırayla mümkün değildir.
        /// </para>
        ///
        /// <para>
        /// <b>Not:</b> test host'ları <c>AddAlwaysDisableUnitOfWorkTransaction()</c> kullandığı
        /// için geri alma davranışı testlerle KANITLANMAZ (bkz. CLAUDE.md). Testler watermark'ın
        /// ilerlemediğini ölçüyor; transaction sınırının kendisi kod okunarak doğrulandı.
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

                return state?.AppliedHash;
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
            bool isRevoked, bool isProtocolMismatch = false, string? error = null) =>
            new()
            {
                IsRevoked = isRevoked,
                IsProtocolMismatch = isProtocolMismatch,
                Error = error ?? (isRevoked ? "Kutu iptal edilmiş" : "Kutu tanınmadı")
            };
    }
}
