using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Data;
using Restaurant.Devices.Identity;
using Restaurant.Sync.Entities;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Runtime
{
    /// <summary>
    /// bkz. REST-296 - bir senkron turunu baştan sona yürüten servis.
    ///
    /// Turun akışı: durumu oku → buluttan delta iste → ATOMİK uygula → durumu ilerlet. Sürüm
    /// yalnızca uygulama başarıyla commit edildikten sonra ilerler; yarım uygulanmış katalogla
    /// ilerletilseydi aradaki değişiklikler sessizce kaybolur ve şube yanlış fiyatla satardı.
    /// </summary>
    public class CatalogSyncService : ISingletonDependency
    {
        private readonly SemaphoreSlim _executionLock = new(1, 1);
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly CatalogSyncOptions _options;
        private readonly IBranchBoxIdentityStore _identityStore;
        private readonly IClock _clock;

        public ILogger<CatalogSyncService> Logger { get; set; }

        public CatalogSyncService(
            IServiceScopeFactory scopeFactory,
            IOptions<CatalogSyncOptions> options,
            IBranchBoxIdentityStore identityStore,
            IClock clock)
        {
            _scopeFactory = scopeFactory;
            _options = options.Value;
            _identityStore = identityStore;
            _clock = clock;

            Logger = NullLogger<CatalogSyncService>.Instance;
        }

        /// <summary>
        /// Tek bir senkron turu koşar. <c>HasMore</c> geldiği sürece sayfa sayfa devam eder.
        /// Sonuç, bir sonraki beklemeyi belirlemek için döner.
        /// </summary>
        public async Task<CatalogSyncResult> RunOnceAsync(CancellationToken cancellationToken = default)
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

        /// <summary>
        /// Normal worker ile başlangıç orkestratörünün aynı katalog durumunu eşzamanlı
        /// ilerletmesini engelleyen kilidin içindeki gerçek tur.
        /// </summary>
        private async Task<CatalogSyncResult> RunExclusiveAsync(CancellationToken cancellationToken)
        {
            if (!_options.IsConfigured)
            {
                // Provizyonlanmamış kutu bir hata durumu değil: kurulum sırası budur.
                return CatalogSyncResult.NotConfigured();
            }

            var identity = await _identityStore.ReadAsync(cancellationToken);
            if (identity == null)
            {
                return CatalogSyncResult.NotConfigured();
            }

            if (identity.IsRevoked)
            {
                return CatalogSyncResult.Rejected(isRevoked: true);
            }

            var pages = 0;
            var totalApplied = 0;
            var hasMore = false;

            while (pages < _options.MaxPagesPerRun && !cancellationToken.IsCancellationRequested)
            {
                var since = await ReadLastVersionAsync();

                Dtos.CatalogSnapshotDto page;

                try
                {
                    page = await FetchAsync(since, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Bulut erişilemez: bu ÇEVRİMDIŞI olmaktır, bozuk olmak değil. Kutu elindeki
                    // katalogla satmaya devam eder.
                    await RecordFailureAsync(ex.Message);
                    Logger.LogWarning(ex, "Katalog senkronu başarısız oldu.");

                    return CatalogSyncResult.Failed(ex.Message);
                }

                if (!page.Accepted)
                {
                    if (page.IsRevoked)
                    {
                        await _identityStore.MarkRevokedAsync(_clock.Now, cancellationToken);
                    }

                    var reason = page.IsRevoked ? "Kutu iptal edilmiş" : "Kutu tanınmadı";
                    await RecordFailureAsync(reason);
                    Logger.LogError("Katalog senkronu reddedildi: {Reason}", reason);

                    return CatalogSyncResult.Rejected(page.IsRevoked);
                }

                // Uygulama ve sürüm ilerletme AYNI iş biriminde: biri olup diğeri olmazsa
                // katalog ile "elimdeki sürüm" birbirini tutmaz.
                var applied = await ApplyAndAdvanceAsync(page, cancellationToken);

                totalApplied += applied;
                pages++;
                hasMore = page.HasMore;

                if (!hasMore)
                {
                    break;
                }
            }

            return CatalogSyncResult.Succeeded(totalApplied, pages, hasMore);
        }

        private async Task<Dtos.CatalogSnapshotDto> FetchAsync(DateTime? since, CancellationToken cancellationToken)
        {
            using var scope = _scopeFactory.CreateScope();
            var client = scope.ServiceProvider.GetRequiredService<ICatalogSyncClient>();

            return await client.FetchAsync(since, cancellationToken);
        }

        private async Task<int> ApplyAndAdvanceAsync(Dtos.CatalogSnapshotDto snapshot, CancellationToken cancellationToken)
        {
            return await InScopeAsync(async provider =>
            {
                var applier = provider.GetRequiredService<ICatalogSnapshotApplier>();
                var clock = provider.GetRequiredService<IClock>();
                var state = await GetOrCreateStateAsync(provider);

                var applied = await applier.ApplyAsync(snapshot, cancellationToken);

                state.RecordSuccess(clock.Now, snapshot.Version);

                var repository = provider.GetRequiredService<IRepository<CatalogSyncState, Guid>>();
                await repository.UpdateAsync(state, autoSave: true);

                return applied;
            });
        }

        private async Task<DateTime?> ReadLastVersionAsync()
        {
            return await InScopeAsync(async provider =>
            {
                var state = await FindStateAsync(provider);

                return state?.LastSyncedVersion;
            });
        }

        private async Task RecordFailureAsync(string error)
        {
            await InScopeAsync(async provider =>
            {
                var clock = provider.GetRequiredService<IClock>();
                var state = await GetOrCreateStateAsync(provider);

                state.RecordFailure(clock.Now, error);

                var repository = provider.GetRequiredService<IRepository<CatalogSyncState, Guid>>();
                await repository.UpdateAsync(state, autoSave: true);

                return true;
            });
        }

        private async Task<CatalogSyncState?> FindStateAsync(IServiceProvider provider)
        {
            var repository = provider.GetRequiredService<IRepository<CatalogSyncState, Guid>>();
            var query = await repository.GetQueryableAsync();

            return query.FirstOrDefault(x => x.OrganizationUnitId == _options.OrganizationUnitId);
        }

        private async Task<CatalogSyncState> GetOrCreateStateAsync(IServiceProvider provider)
        {
            var existing = await FindStateAsync(provider);

            if (existing != null)
            {
                return existing;
            }

            var repository = provider.GetRequiredService<IRepository<CatalogSyncState, Guid>>();
            var created = new CatalogSyncState(Guid.NewGuid(), _options.OrganizationUnitId);

            return await repository.InsertAsync(created, autoSave: true);
        }

        /// <summary>
        /// Her iş birimi kendi kapsamında ve kutunun kiracı/şube bağlamında koşar: senkron bir
        /// HTTP isteğinin içinde değildir ve o bağlamı kuran başka kimse yoktur.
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

                using var uow = uowManager.Begin(requiresNew: true);

                var result = await action(provider);

                await uow.CompleteAsync();

                return result;
            }
        }
    }

    /// <summary>Bir senkron turunun sonucu; döngü beklemesini buna göre ayarlar.</summary>
    public class CatalogSyncResult
    {
        public bool IsConfigured { get; private init; } = true;

        public bool IsSuccess { get; private init; }

        public bool IsRevoked { get; private init; }

        public int AppliedRecordCount { get; private init; }

        public int PageCount { get; private init; }

        /// <summary>Tur sayfa sınırına ulaştığında bulutta hâlâ uygulanmamış katalog var mı.</summary>
        public bool HasMore { get; private init; }

        public string? Error { get; private init; }

        public static CatalogSyncResult NotConfigured() => new() { IsConfigured = false };

        public static CatalogSyncResult Succeeded(int applied, int pages, bool hasMore = false) =>
            new() { IsSuccess = true, AppliedRecordCount = applied, PageCount = pages, HasMore = hasMore };

        public static CatalogSyncResult Failed(string error) => new() { Error = error };

        public static CatalogSyncResult Rejected(bool isRevoked) =>
            new() { IsRevoked = isRevoked, Error = isRevoked ? "Kutu iptal edilmiş" : "Kutu tanınmadı" };
    }
}
