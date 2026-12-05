using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Data;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Outbox;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Events;

public interface ISyncEventMetricsProvider
{
    Task<SyncEventMetrics> GetAsync(CancellationToken cancellationToken = default);
}

/// <param name="PendingCount">Gönderilmeyi bekleyen olay sayısı (kalıcı retle durmuş akışların olayları hariç).</param>
/// <param name="RejectedStreamCount">Başı kalıcı retle durmuş akış sayısı; kendiliğinden düzelmez.</param>
public sealed record SyncEventMetrics(
    int PendingCount,
    long? OldestPendingAgeSeconds,
    int RejectedStreamCount,
    DateTime? LastSuccessAt,
    string? LastError);

public class SyncEventMetricsProvider : ISyncEventMetricsProvider, ITransientDependency
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly SyncCommandOptions _boxOptions;
    private readonly IClock _clock;

    public SyncEventMetricsProvider(IServiceScopeFactory scopeFactory, IOptions<SyncCommandOptions> boxOptions, IClock clock)
    {
        _scopeFactory = scopeFactory;
        _boxOptions = boxOptions.Value;
        _clock = clock;
    }

    public async Task<SyncEventMetrics> GetAsync(CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var provider = scope.ServiceProvider;

        using (provider.GetRequiredService<ICurrentTenant>().Change(_boxOptions.TenantId))
        {
            provider.GetRequiredService<ICurrentOrganizationUnit>().Change(_boxOptions.OrganizationUnitId);
            using var uow = provider.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);

            var query = (await provider.GetRequiredService<IRepository<SyncEventOutbox, Guid>>().GetQueryableAsync())
                .Where(x => x.TenantId == _boxOptions.TenantId && x.OrganizationUnitId == _boxOptions.OrganizationUnitId);

            var rejectedStreams = await query
                .Where(x => x.Status == SyncEventOutboxStatus.Rejected)
                .Select(x => x.StreamId)
                .Distinct()
                .ToListAsync(cancellationToken);
            var pending = query.Where(x => x.Status == SyncEventOutboxStatus.Pending && !rejectedStreams.Contains(x.StreamId));
            var pendingCount = await pending.CountAsync(cancellationToken);
            var oldestAt = await pending.MinAsync(x => (DateTime?)x.OccurredAt, cancellationToken);
            var lastSuccessAt = await query
                .Where(x => x.Status == SyncEventOutboxStatus.Sent)
                .MaxAsync(x => x.SentAt, cancellationToken);
            var lastError = await query
                .Where(x => x.LastError != null)
                .OrderByDescending(x => x.LastAttemptAt)
                .Select(x => x.LastError)
                .FirstOrDefaultAsync(cancellationToken);

            return new SyncEventMetrics(
                pendingCount,
                oldestAt.HasValue ? (long)Math.Max(0, (_clock.Now - oldestAt.Value).TotalSeconds) : null,
                rejectedStreams.Count,
                lastSuccessAt,
                lastError);
        }
    }
}
