using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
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

namespace Restaurant.Sync.Outbox;

public interface ISyncCommandMetricsProvider
{
    Task<SyncCommandMetrics> GetAsync(CancellationToken cancellationToken = default);
}

public sealed record SyncCommandMetrics(
    int PendingCount,
    long? OldestPendingAgeSeconds,
    int DeadLetteredCount,
    DateTime? LastSuccessAt,
    string? LastError);

public class SyncCommandMetricsProvider : ISyncCommandMetricsProvider, ITransientDependency
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly SyncCommandOptions _options;
    private readonly IClock _clock;

    public SyncCommandMetricsProvider(
        IServiceScopeFactory scopeFactory,
        IOptions<SyncCommandOptions> options,
        IClock clock)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _clock = clock;
    }

    public async Task<SyncCommandMetrics> GetAsync(CancellationToken cancellationToken = default)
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
            var repository = provider.GetRequiredService<IRepository<SyncCommand, Guid>>();
            var query = (await repository.GetQueryableAsync()).Where(x =>
                x.TenantId == _options.TenantId &&
                x.OrganizationUnitId == _options.OrganizationUnitId);

            var pendingStatuses = new[]
            {
                SyncCommandStatus.Pending,
                SyncCommandStatus.Sending,
                SyncCommandStatus.Failed
            };
            var pending = query.Where(x => pendingStatuses.Contains(x.Status));
            var pendingCount = await pending.CountAsync(cancellationToken);
            var oldestAt = await pending
                .OrderBy(x => x.Seq)
                .Select(x => (DateTime?)x.OccurredAt)
                .FirstOrDefaultAsync(cancellationToken);
            var deadLetteredCount = await query.CountAsync(
                x => x.Status == SyncCommandStatus.DeadLettered,
                cancellationToken);
            var lastSuccessAt = await query
                .Where(x => x.Status == SyncCommandStatus.Sent)
                .MaxAsync(x => (DateTime?)x.CompletedAt, cancellationToken);
            var lastError = await query
                .Where(x => x.Status == SyncCommandStatus.DeadLettered || x.Status == SyncCommandStatus.Failed)
                .OrderBy(x => x.Seq)
                .Select(x => x.LastError)
                .FirstOrDefaultAsync(cancellationToken);

            await uow.CompleteAsync(cancellationToken);

            long? age = oldestAt.HasValue
                ? Math.Max(0, (long)(_clock.Now - oldestAt.Value).TotalSeconds)
                : null;
            return new SyncCommandMetrics(
                pendingCount,
                age,
                deadLetteredCount,
                lastSuccessAt,
                lastError);
        }
    }
}
