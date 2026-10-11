using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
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

/// <summary>
/// Olay outbox'ını akış bazında boşaltır. Her akışın gönderilmemiş en küçük sıralı olayı akışın
/// başıdır; yalnız baş gönderilir, böylece aynı akışta sonraki olay öncekinden önce gitmez. Bir
/// akışın başı beklerken ya da kalıcı retle durmuşken diğer akışların başları gönderilir.
///
/// <para>
/// Şube sırasında olaydan önce gelen bir komut bulutta kabul edilmemişse olay gönderilmez: bulut
/// olayı yazmadan önce komutun yarattığı kayda bakabilir.
/// </para>
/// </summary>
public class SyncEventDispatchService : ITransientDependency
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ISyncEventClient _client;
    private readonly SyncEventSyncOptions _options;
    private readonly SyncCommandOptions _boxOptions;
    private readonly IClock _clock;

    public ILogger<SyncEventDispatchService> Logger { get; set; } = NullLogger<SyncEventDispatchService>.Instance;

    public SyncEventDispatchService(
        IServiceScopeFactory scopeFactory,
        ISyncEventClient client,
        IOptions<SyncEventSyncOptions> options,
        IOptions<SyncCommandOptions> boxOptions,
        IClock clock)
    {
        _scopeFactory = scopeFactory;
        _client = client;
        _options = options.Value;
        _boxOptions = boxOptions.Value;
        _clock = clock;
    }

    /// <summary>Gönderilebilir başlar bitene ya da tur sınırına kadar gönderir; gönderilen olay sayısını döner.</summary>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        if (!_boxOptions.IsConfigured)
        {
            return 0;
        }

        var sent = 0;
        var attempted = new HashSet<Guid>();

        while (sent < _options.MaxEventsPerRun)
        {
            var heads = (await FindDueHeadsAsync(cancellationToken))
                .Where(x => !attempted.Contains(x.Id))
                .Take(_options.MaxEventsPerRun - sent)
                .ToList();

            if (heads.Count == 0)
            {
                return sent;
            }

            foreach (var head in heads)
            {
                attempted.Add(head.Id);
                var result = await SendAsync(head, cancellationToken);
                await RecordAsync(head.Id, result, cancellationToken);

                if (result.IsSuccess)
                {
                    sent++;
                    continue;
                }

                Logger.LogWarning(
                    "Olay gönderilemedi. Akış={StreamId}, Sıra={StreamSeq}, Kalıcı={Permanent}, Hata={Error}",
                    head.StreamId, head.StreamSeq, result.IsPermanentFailure, result.Error);
            }
        }

        return sent;
    }

    private async Task<SyncEventSendResult> SendAsync(SyncEventOutbox head, CancellationToken cancellationToken)
    {
        try
        {
            return await _client.SendAsync(head, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            return SyncEventSendResult.TransientFailure(exception.GetType().Name);
        }
    }

    /// <summary>
    /// Her akışın başı; başı kalıcı retle durmuş ya da beklemesi sürmekte olan akış atlanır. Şubenin
    /// önceki olaylarını bekleyen baş, kendinden küçük sıralı gönderilmemiş bir olay varken atlanır.
    /// </summary>
    private Task<List<SyncEventOutbox>> FindDueHeadsAsync(CancellationToken cancellationToken)
    {
        return InScopeAsync(async provider =>
        {
            var query = await provider.GetRequiredService<IRepository<SyncEventOutbox, Guid>>().GetQueryableAsync();
            var unsent = await query
                .Where(x => x.TenantId == _boxOptions.TenantId &&
                            x.OrganizationUnitId == _boxOptions.OrganizationUnitId &&
                            x.Status != SyncEventOutboxStatus.Sent)
                .ToListAsync(cancellationToken);

            var commands = await provider.GetRequiredService<IRepository<SyncCommand, Guid>>().GetQueryableAsync();
            var firstUnsentCommand = await commands
                .Where(x => x.TenantId == _boxOptions.TenantId &&
                            x.OrganizationUnitId == _boxOptions.OrganizationUnitId &&
                            x.Status != SyncCommandStatus.Sent)
                .MinAsync(x => (long?)x.Seq, cancellationToken);

            var firstUnsentEvent = unsent.Count == 0 ? (long?)null : unsent.Min(x => x.BranchSeq);

            var now = _clock.Now;
            return unsent
                .GroupBy(x => x.StreamId, StringComparer.Ordinal)
                .Select(stream => stream.OrderBy(x => x.StreamSeq).First())
                .Where(head => head.IsDue(now))
                .Where(head => !firstUnsentCommand.HasValue || head.BranchSeq < firstUnsentCommand.Value)
                .Where(head => !head.WaitsForBranch || head.BranchSeq <= firstUnsentEvent)
                .OrderBy(head => head.OccurredAt)
                .ThenBy(head => head.StreamSeq)
                .ToList();
        }, cancellationToken);
    }

    private Task RecordAsync(Guid eventId, SyncEventSendResult result, CancellationToken cancellationToken)
    {
        return InScopeAsync(async provider =>
        {
            var repository = provider.GetRequiredService<IRepository<SyncEventOutbox, Guid>>();
            var @event = await repository.GetAsync(eventId, cancellationToken: cancellationToken);
            var now = _clock.Now;

            if (result.IsSuccess)
            {
                @event.MarkSent(now);
            }
            else if (result.IsPermanentFailure)
            {
                @event.Reject(result.Error, now);
            }
            else
            {
                @event.FailTransient(result.Error, now, _options.BaseRetryDelay, _options.MaxRetryDelay);
            }

            await repository.UpdateAsync(@event, autoSave: true, cancellationToken);
            return true;
        }, cancellationToken);
    }

    private async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> action, CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var provider = scope.ServiceProvider;
        var currentOu = provider.GetRequiredService<ICurrentOrganizationUnit>();

        using (provider.GetRequiredService<ICurrentTenant>().Change(_boxOptions.TenantId))
        {
            currentOu.Change(_boxOptions.OrganizationUnitId);
            using var uow = provider.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
            var result = await action(provider);
            await uow.CompleteAsync(cancellationToken);
            return result;
        }
    }
}
