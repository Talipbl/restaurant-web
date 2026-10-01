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

namespace Restaurant.Sync.BranchCommands;

public interface IBranchCommandInboxMetricsProvider
{
    Task<BranchCommandInboxMetrics> GetAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// bkz. REST-330 - buluttan gelen şube komutlarının (REST-329) kutudaki birikimi.
/// <see cref="BranchCommandOutcome.ManualIntervention"/> kendiliğinden düzelmez; kanal
/// raporunda dead-letter sayılır. <see cref="BranchCommandOutcome.Rejected"/> ise
/// sonuçlanmış bir karardır ve buluta bildirilmiştir, birikim sayılmaz.
/// </summary>
public sealed record BranchCommandInboxMetrics(
    int PendingCount,
    long? OldestPendingAgeSeconds,
    int ManualInterventionCount,
    DateTime? LastCompletedAt,
    string? LastErrorCode);

public class BranchCommandInboxMetricsProvider : IBranchCommandInboxMetricsProvider, ITransientDependency
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly BranchCommandOptions _options;
    private readonly IClock _clock;

    public BranchCommandInboxMetricsProvider(
        IServiceScopeFactory scopeFactory,
        IOptions<BranchCommandOptions> options,
        IClock clock)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _clock = clock;
    }

    /// <summary>
    /// Kendi scope'unda, kiracı + şube bağlamı kurularak okunur: çağıran heartbeat worker'ıdır
    /// ve ortamda şube yoktur (bkz. <c>SyncCommandMetricsProvider</c>).
    /// </summary>
    public async Task<BranchCommandInboxMetrics> GetAsync(CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var provider = scope.ServiceProvider;

        using (provider.GetRequiredService<ICurrentTenant>().Change(_options.TenantId))
        {
            provider.GetRequiredService<ICurrentOrganizationUnit>().Change(_options.OrganizationUnitId);
            using var uow = provider.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true);

            var query = (await provider.GetRequiredService<IRepository<BranchCommandInbox, Guid>>()
                    .GetQueryableAsync())
                .Where(x => x.OrganizationUnitId == _options.OrganizationUnitId);

            var pendingOutcomes = new[]
            {
                BranchCommandOutcome.Executing,
                BranchCommandOutcome.RetryableFailure,
                BranchCommandOutcome.AwaitingReplay
            };
            var pending = query.Where(x => pendingOutcomes.Contains(x.Outcome));
            var pendingCount = await pending.CountAsync(cancellationToken);
            var oldestAt = await pending
                .OrderBy(x => x.FirstReceivedAt)
                .Select(x => (DateTime?)x.FirstReceivedAt)
                .FirstOrDefaultAsync(cancellationToken);
            var manualCount = await query.CountAsync(
                x => x.Outcome == BranchCommandOutcome.ManualIntervention, cancellationToken);
            var lastCompletedAt = await query
                .Where(x => x.Outcome == BranchCommandOutcome.Completed || x.Outcome == BranchCommandOutcome.AwaitingReplay)
                .MaxAsync(x => x.CompletedAt, cancellationToken);
            var lastErrorCode = await query
                .Where(x => x.Outcome == BranchCommandOutcome.RetryableFailure ||
                            x.Outcome == BranchCommandOutcome.ManualIntervention)
                .OrderByDescending(x => x.LastAttemptAt)
                .Select(x => x.ErrorCode)
                .FirstOrDefaultAsync(cancellationToken);

            await uow.CompleteAsync(cancellationToken);

            long? age = oldestAt.HasValue
                ? Math.Max(0, (long)(_clock.Now - oldestAt.Value).TotalSeconds)
                : null;

            return new BranchCommandInboxMetrics(pendingCount, age, manualCount, lastCompletedAt, lastErrorCode);
        }
    }
}
