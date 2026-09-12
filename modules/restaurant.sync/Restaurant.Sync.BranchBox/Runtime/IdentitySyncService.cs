using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Identity;
using Restaurant.Shared.Data;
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
    /// bkz. REST-297 - kimlik senkronunun bir turunu koşar.
    ///
    /// Katalog servisiyle aynı iskelet, iki farkla: reddedilme burada girişi de etkiler ve
    /// bayatlık eşiği çok daha kısadır. Ortak bir tabana çıkarılmadı çünkü iki kanalın
    /// "başarısızlıkta ne olur" cevabı farklı ve tek bir tabanda bu fark gizlenirdi.
    /// </summary>
    public class IdentitySyncService : ITransientDependency
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IdentitySyncOptions _options;
        private readonly IBranchBoxIdentityStore _identityStore;
        private readonly IClock _clock;

        public ILogger<IdentitySyncService> Logger { get; set; }

        public IdentitySyncService(
            IServiceScopeFactory scopeFactory,
            IOptions<IdentitySyncOptions> options,
            IBranchBoxIdentityStore identityStore,
            IClock clock)
        {
            _scopeFactory = scopeFactory;
            _options = options.Value;
            _identityStore = identityStore;
            _clock = clock;

            Logger = NullLogger<IdentitySyncService>.Instance;
        }

        public async Task<IdentitySyncResult> RunOnceAsync(CancellationToken cancellationToken = default)
        {
            if (!_options.IsConfigured)
            {
                return IdentitySyncResult.NotConfigured();
            }

            var identity = await _identityStore.ReadAsync(cancellationToken);
            if (identity == null)
            {
                return IdentitySyncResult.NotConfigured();
            }

            if (identity.IsRevoked)
            {
                return IdentitySyncResult.Rejected(isRevoked: true);
            }

            var pages = 0;
            var totalApplied = 0;
            var hasMore = false;

            while (pages < _options.MaxPagesPerRun && !cancellationToken.IsCancellationRequested)
            {
                var since = await ReadLastVersionAsync();

                Dtos.IdentitySnapshotDto page;

                try
                {
                    page = await FetchAsync(since, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Bulut erişilemez: kutu son bilinen kullanıcı listesiyle çalışmaya devam
                    // eder. ADR'de kabul edilmiş iptal gecikmesi tam olarak buradan doğar.
                    await RecordFailureAsync(ex.Message);
                    Logger.LogWarning(ex, "Kimlik senkronu başarısız oldu.");

                    return IdentitySyncResult.Failed(ex.Message);
                }

                if (!page.Accepted)
                {
                    if (page.IsRevoked)
                    {
                        await _identityStore.MarkRevokedAsync(_clock.Now, cancellationToken);
                    }

                    var reason = page.IsRevoked ? "Kutu iptal edilmiş" : "Kutu tanınmadı";
                    await RecordFailureAsync(reason);
                    Logger.LogError("Kimlik senkronu reddedildi: {Reason}", reason);

                    return IdentitySyncResult.Rejected(page.IsRevoked);
                }

                // Uygulama ve sürüm ilerletme AYNI iş biriminde: biri olup diğeri olmazsa kutu
                // yarım bir kullanıcı listesini "güncel" sanır.
                var applied = await ApplyAndAdvanceAsync(page, cancellationToken);

                totalApplied += applied;
                pages++;
                hasMore = page.HasMore;

                if (!page.HasMore)
                {
                    break;
                }
            }

            return IdentitySyncResult.Succeeded(totalApplied, pages, hasMore);
        }

        private async Task<Dtos.IdentitySnapshotDto> FetchAsync(DateTime? since, CancellationToken cancellationToken)
        {
            using var scope = _scopeFactory.CreateScope();
            var client = scope.ServiceProvider.GetRequiredService<IIdentitySyncClient>();

            return await client.FetchAsync(since, cancellationToken);
        }

        private async Task<int> ApplyAndAdvanceAsync(
            Dtos.IdentitySnapshotDto snapshot,
            CancellationToken cancellationToken)
        {
            return await InScopeAsync(async provider =>
            {
                var applier = provider.GetRequiredService<IIdentitySnapshotApplier>();
                var clock = provider.GetRequiredService<IClock>();
                var state = await GetOrCreateStateAsync(provider);

                var applied = await applier.ApplyAsync(snapshot, cancellationToken);

                state.RecordSuccess(clock.Now, snapshot.Version);

                var repository = provider.GetRequiredService<IRepository<IdentitySyncState, Guid>>();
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

                var repository = provider.GetRequiredService<IRepository<IdentitySyncState, Guid>>();
                await repository.UpdateAsync(state, autoSave: true);

                return true;
            });
        }

        private async Task<IdentitySyncState?> FindStateAsync(IServiceProvider provider)
        {
            var repository = provider.GetRequiredService<IRepository<IdentitySyncState, Guid>>();
            var query = await repository.GetQueryableAsync();

            return query.FirstOrDefault(x => x.OrganizationUnitId == _options.OrganizationUnitId);
        }

        private async Task<IdentitySyncState> GetOrCreateStateAsync(IServiceProvider provider)
        {
            var existing = await FindStateAsync(provider);

            if (existing != null)
            {
                return existing;
            }

            var repository = provider.GetRequiredService<IRepository<IdentitySyncState, Guid>>();
            var created = new IdentitySyncState(Guid.NewGuid(), _options.OrganizationUnitId);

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

    /// <summary>Bir kimlik senkron turunun sonucu; döngü beklemesini buna göre ayarlar.</summary>
    public class IdentitySyncResult
    {
        public bool IsConfigured { get; private init; } = true;

        public bool IsSuccess { get; private init; }

        public bool IsRevoked { get; private init; }

        public int AppliedRecordCount { get; private init; }

        public int PageCount { get; private init; }

        public string? Error { get; private init; }

        /// <summary>
        /// bkz. REST-319 - tur sayfa sınırına (<c>MaxPagesPerRun</c>) takıldı ve bulutta hâlâ
        /// kayıt var. Periyodik senkron için önemsiz (bir sonraki tur devam eder), ama bootstrap
        /// "kimlik tamam mı" sorusunu buna bakarak cevaplar: başarılı bir tur, BİTMİŞ bir snapshot
        /// demek değildir.
        /// </summary>
        public bool HasMore { get; private init; }

        public static IdentitySyncResult NotConfigured() => new() { IsConfigured = false };

        public static IdentitySyncResult Succeeded(int applied, int pages, bool hasMore = false) =>
            new() { IsSuccess = true, AppliedRecordCount = applied, PageCount = pages, HasMore = hasMore };

        public static IdentitySyncResult Failed(string error) => new() { Error = error };

        public static IdentitySyncResult Rejected(bool isRevoked) =>
            new() { IsRevoked = isRevoked, Error = isRevoked ? "Kutu iptal edilmiş" : "Kutu tanınmadı" };
    }
}
