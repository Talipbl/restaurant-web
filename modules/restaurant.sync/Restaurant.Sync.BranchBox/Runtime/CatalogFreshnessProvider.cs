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
    /// bkz. REST-296 - "katalogum ne kadar eski" sorusunun cevabı.
    ///
    /// Bayatlık satışı DURDURMAZ, uyarı üretir: internet kesikken şube çalışmaya devam eder ve
    /// kasiyerin yapabileceği bir şey yoktur. Kutuyu durdurmak, çevrimdışı çalışmayı mümkün
    /// kılmak için verilen bütün emeği geri alırdı (bkz. ADR.md → iki kesinti türü).
    /// </summary>
    public class CatalogFreshnessProvider : ICatalogFreshnessProvider, ITransientDependency
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly CatalogSyncOptions _options;

        public CatalogFreshnessProvider(
            IServiceScopeFactory scopeFactory,
            IOptions<CatalogSyncOptions> options)
        {
            _scopeFactory = scopeFactory;
            _options = options.Value;
        }

        public async Task<CatalogFreshnessDto> GetAsync()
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

                var repository = provider.GetRequiredService<IRepository<CatalogSyncState, Guid>>();
                var query = await repository.GetQueryableAsync();
                var state = query.FirstOrDefault(x => x.OrganizationUnitId == _options.OrganizationUnitId);

                var now = clock.Now;

                var result = state == null
                    ? new CatalogFreshnessDto
                    {
                        // Hiç senkron olmamış kutunun kataloğu yoktur; bu en bayat hâldir.
                        HasEverSynced = false,
                        IsStale = true
                    }
                    : new CatalogFreshnessDto
                    {
                        HasEverSynced = state.LastSuccessAt.HasValue,
                        LastSuccessAt = state.LastSuccessAt,
                        LastAttemptAt = state.LastAttemptAt,
                        Age = state.GetAge(now),
                        IsStale = state.IsStale(now, _options.StaleThreshold),
                        LastError = state.LastError,
                        ConsecutiveFailureCount = state.ConsecutiveFailureCount,
                        CatalogVersion = state.LastSyncedVersion,
                        FeedGeneration = state.FeedGeneration,
                        LastAppliedSequence = state.LastAppliedSequence
                    };

                await uow.CompleteAsync();

                return result;
            }
        }
    }

    public interface ICatalogFreshnessProvider
    {
        Task<CatalogFreshnessDto> GetAsync();
    }

    /// <summary>Kutunun katalog sağlığı; kasiyer arayüzü ve heartbeat bunu gösterir.</summary>
    public class CatalogFreshnessDto
    {
        public bool HasEverSynced { get; set; }

        public DateTime? LastSuccessAt { get; set; }

        public DateTime? LastAttemptAt { get; set; }

        public TimeSpan? Age { get; set; }

        /// <summary>Eşiği aştı. UYARI üretir, satışı durdurmaz.</summary>
        public bool IsStale { get; set; }

        public string? LastError { get; set; }

        public int ConsecutiveFailureCount { get; set; }

        public DateTime? CatalogVersion { get; set; }

        /// <summary>bkz. REST-330 - change-feed nesli; kanal zaman damgası yolundaysa null.</summary>
        public Guid? FeedGeneration { get; set; }

        /// <summary>bkz. REST-330 - uygulanan son feed sırası; kanal zaman damgası yolundaysa null.</summary>
        public long? LastAppliedSequence { get; set; }
    }
}
