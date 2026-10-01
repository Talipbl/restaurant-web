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
    /// bkz. REST-326 - "yapılandırmam ne kadar eski ve hangi sürümdeyim" sorusunun cevabı
    /// (kabul kriteri 7).
    ///
    /// <para>
    /// <see cref="CatalogFreshnessProvider"/> ile aynı kalıp; tek farkı UYGULANMIŞ ÖZETİ de
    /// taşıması. Kanal delta değil ayna olduğu için "elimde hangi sürüm var" sorusunun cevabı
    /// bir zaman damgası değil, içeriğin özetidir: aynı özet iki tarafta da aynı yapılandırma
    /// demektir, damga ise yalnız ne zaman üretildiğini söyler.
    /// </para>
    ///
    /// <para>
    /// Bayatlık satışı DURDURMAZ, uyarı üretir (bkz. ADR.md → iki kesinti türü).
    /// </para>
    /// </summary>
    public class ConfigurationFreshnessProvider : IConfigurationFreshnessProvider, ITransientDependency
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ConfigurationSyncOptions _options;

        public ConfigurationFreshnessProvider(
            IServiceScopeFactory scopeFactory,
            IOptions<ConfigurationSyncOptions> options)
        {
            _scopeFactory = scopeFactory;
            _options = options.Value;
        }

        public async Task<ConfigurationFreshnessDto> GetAsync()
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

                var repository = provider.GetRequiredService<IRepository<ConfigurationSyncState, Guid>>();
                var query = await repository.GetQueryableAsync();
                var state = query.FirstOrDefault(x => x.OrganizationUnitId == _options.OrganizationUnitId);

                var now = clock.Now;

                var result = state == null
                    ? new ConfigurationFreshnessDto
                    {
                        // Hiç uygulanmamış kanal en bayat hâldir. Kanal kiracıda KAPALI olabilir
                        // ve bu da bu duruma yol açar; ikisini ayırmak bulutun işidir, çünkü
                        // bayrağı o biliyor (bkz. SyncSettings.ConfigurationSyncEnabled).
                        HasEverSynced = false,
                        IsStale = true
                    }
                    : new ConfigurationFreshnessDto
                    {
                        HasEverSynced = state.LastSuccessAt.HasValue,
                        LastSuccessAt = state.LastSuccessAt,
                        LastAttemptAt = state.LastAttemptAt,
                        Age = state.GetAge(now),
                        IsStale = state.IsStale(now, _options.StaleThreshold),
                        LastError = state.LastError,
                        ConsecutiveFailureCount = state.ConsecutiveFailureCount,
                        AppliedHash = state.AppliedHash,
                        ConfigurationVersion = state.LastSyncedVersion
                    };

                await uow.CompleteAsync();

                return result;
            }
        }
    }

    public interface IConfigurationFreshnessProvider
    {
        Task<ConfigurationFreshnessDto> GetAsync();
    }

    /// <summary>Kutunun yapılandırma sağlığı; kutu durum ucu ve (REST-330 ile) heartbeat gösterir.</summary>
    public class ConfigurationFreshnessDto
    {
        public bool HasEverSynced { get; set; }

        public DateTime? LastSuccessAt { get; set; }

        public DateTime? LastAttemptAt { get; set; }

        public TimeSpan? Age { get; set; }

        /// <summary>Eşiği aştı. UYARI üretir, satışı durdurmaz.</summary>
        public bool IsStale { get; set; }

        public string? LastError { get; set; }

        public int ConsecutiveFailureCount { get; set; }

        /// <summary>Uygulanmış yapılandırmanın özeti; buluttakiyle karşılaştırılabilir tek değer.</summary>
        public string? AppliedHash { get; set; }

        public DateTime? ConfigurationVersion { get; set; }
    }
}
