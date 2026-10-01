using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Data;
using Restaurant.Sync.Entities;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Runtime
{
    /// <summary>
    /// bkz. REST-297 - "kullanıcı listem ne kadar eski" sorusunun cevabı.
    ///
    /// <para>
    /// Katalog bayatlığından (<see cref="CatalogFreshnessProvider"/>) AYRI bir soru ve sonucu da
    /// ayrı: bayat katalog yanlış fiyattır, uyarı üretir ve satışı durdurmaz. Bayat kullanıcı
    /// listesi ise iptal edilmiş bir kullanıcının hâlâ giriş yapabilmesidir; belli bir noktadan
    /// sonra oturum politikası devreye girer (bkz. <c>BranchBoxOptions.OfflineSessionLifetime</c>).
    /// </para>
    /// </summary>
    public class IdentityFreshnessProvider : IIdentityFreshnessProvider, ITransientDependency
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IdentitySyncOptions _options;

        public IdentityFreshnessProvider(
            IServiceScopeFactory scopeFactory,
            IOptions<IdentitySyncOptions> options)
        {
            _scopeFactory = scopeFactory;
            _options = options.Value;
        }

        public async Task<IdentityFreshnessDto> GetAsync()
        {
            using var scope = _scopeFactory.CreateScope();
            var provider = scope.ServiceProvider;

            var currentTenant = provider.GetRequiredService<ICurrentTenant>();
            var currentOu = provider.GetRequiredService<ICurrentOrganizationUnit>();
            var uowManager = provider.GetRequiredService<IUnitOfWorkManager>();
            var clock = provider.GetRequiredService<IClock>();

            using (currentTenant.Change(_options.TenantId))
            {
                currentOu.Change(_options.OrganizationUnitId);

                using var uow = uowManager.Begin(requiresNew: true);

                var repository = provider.GetRequiredService<IRepository<IdentitySyncState, Guid>>();
                var query = await repository.GetQueryableAsync();
                var state = query.FirstOrDefault(x => x.OrganizationUnitId == _options.OrganizationUnitId);

                var now = clock.Now;

                var result = state == null
                    ? new IdentityFreshnessDto
                    {
                        // Hiç senkron olmamış kutuda kullanıcı listesi yoktur; en bayat hâl budur.
                        HasEverSynced = false,
                        IsStale = true
                    }
                    : new IdentityFreshnessDto
                    {
                        HasEverSynced = state.LastSuccessAt.HasValue,
                        LastSuccessAt = state.LastSuccessAt,
                        LastAttemptAt = state.LastAttemptAt,
                        Age = state.GetAge(now),
                        IsStale = state.IsStale(now, _options.StaleThreshold),
                        LastError = state.LastError,
                        ConsecutiveFailureCount = state.ConsecutiveFailureCount,
                        IdentityVersion = state.LastSyncedVersion,
                        FeedGeneration = state.FeedGeneration,
                        LastAppliedSequence = state.LastAppliedSequence
                    };

                await uow.CompleteAsync();

                return result;
            }
        }
    }

    public interface IIdentityFreshnessProvider
    {
        Task<IdentityFreshnessDto> GetAsync();
    }

    /// <summary>Kutunun kimlik verisi sağlığı; oturum politikası ve sağlık ucu bunu okur.</summary>
    public class IdentityFreshnessDto
    {
        public bool HasEverSynced { get; set; }

        public DateTime? LastSuccessAt { get; set; }

        public DateTime? LastAttemptAt { get; set; }

        /// <summary>
        /// Son başarılı senkronun üzerinden geçen süre. Hiç senkron olmamışsa <c>null</c>'dır ve
        /// çağıran bunu "sınırsız eski" olarak yorumlamalıdır.
        /// </summary>
        public TimeSpan? Age { get; set; }

        /// <summary>Uyarı eşiğini aştı. Tek başına oturumu DÜŞÜRMEZ.</summary>
        public bool IsStale { get; set; }

        public string? LastError { get; set; }

        public int ConsecutiveFailureCount { get; set; }

        /// <summary>bkz. REST-330 - zaman damgası yolunda uygulanan son sürüm.</summary>
        public DateTime? IdentityVersion { get; set; }

        /// <summary>bkz. REST-330 - change-feed nesli; kanal zaman damgası yolundaysa null.</summary>
        public Guid? FeedGeneration { get; set; }

        /// <summary>bkz. REST-330 - uygulanan son feed sırası; kanal zaman damgası yolundaysa null.</summary>
        public long? LastAppliedSequence { get; set; }
    }
}
