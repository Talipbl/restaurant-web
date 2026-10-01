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

namespace Restaurant.Sync.Runtime;

/// <summary>REST-327 uygulanmış tanım sürümü, özeti ve tazelik bilgisini raporlar.</summary>
public class DefinitionFreshnessProvider : IDefinitionFreshnessProvider, ITransientDependency
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly DefinitionSyncOptions _options;

    public DefinitionFreshnessProvider(
        IServiceScopeFactory scopeFactory,
        IOptions<DefinitionSyncOptions> options)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
    }

    public async Task<DefinitionFreshnessDto> GetAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var provider = scope.ServiceProvider;
        using (provider.GetRequiredService<ICurrentTenant>().Change(_options.TenantId))
        {
            provider.GetRequiredService<ICurrentOrganizationUnit>().Change(_options.OrganizationUnitId);
            using var uow = provider.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);
            var repository = provider.GetRequiredService<IRepository<DefinitionSyncState, Guid>>();
            var query = await repository.GetQueryableAsync();
            var state = query.FirstOrDefault(x => x.OrganizationUnitId == _options.OrganizationUnitId);
            var now = provider.GetRequiredService<IClock>().Now;

            var result = state == null
                ? new DefinitionFreshnessDto { IsStale = true }
                : new DefinitionFreshnessDto
                {
                    HasEverSynced = state.LastSuccessAt.HasValue,
                    LastSuccessAt = state.LastSuccessAt,
                    LastAttemptAt = state.LastAttemptAt,
                    Age = state.GetAge(now),
                    IsStale = state.IsStale(now, _options.StaleThreshold),
                    LastError = state.LastError,
                    ConsecutiveFailureCount = state.ConsecutiveFailureCount,
                    AppliedHash = state.AppliedHash,
                    DefinitionVersion = state.LastSyncedVersion
                };

            await uow.CompleteAsync();
            return result;
        }
    }
}

public interface IDefinitionFreshnessProvider
{
    Task<DefinitionFreshnessDto> GetAsync();
}

public class DefinitionFreshnessDto
{
    public bool HasEverSynced { get; set; }
    public DateTime? LastSuccessAt { get; set; }
    public DateTime? LastAttemptAt { get; set; }
    public TimeSpan? Age { get; set; }
    public bool IsStale { get; set; }
    public string? LastError { get; set; }
    public int ConsecutiveFailureCount { get; set; }
    public string? AppliedHash { get; set; }
    public DateTime? DefinitionVersion { get; set; }
}
