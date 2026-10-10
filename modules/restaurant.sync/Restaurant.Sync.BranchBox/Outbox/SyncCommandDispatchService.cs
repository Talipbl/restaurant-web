using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Data;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;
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

/// <summary>
/// Outbox'ın en küçük bekleyen sırasını kiralar, buluta gönderir ve sonucu kalıcılaştırır. Şube
/// sırasında komuttan önce gelen bir olay bulutta kabul edilmemişse komut beklenir: bulut komutu
/// yeniden çalıştırırken o olayın yazdığı veriye bakabilir (kasa kapanışı ödemelere bakar).
/// </summary>
public class SyncCommandDispatchService : ITransientDependency
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ISyncCommandClient _client;
    private readonly SyncCommandOptions _options;
    private readonly IClock _clock;
    private readonly string _leaseOwner = $"{Environment.MachineName}:{Guid.NewGuid():N}";

    public ILogger<SyncCommandDispatchService> Logger { get; set; } = NullLogger<SyncCommandDispatchService>.Instance;

    public SyncCommandDispatchService(
        IServiceScopeFactory scopeFactory,
        ISyncCommandClient client,
        IOptions<SyncCommandOptions> options,
        IClock clock)
    {
        _scopeFactory = scopeFactory;
        _client = client;
        _options = options.Value;
        _clock = clock;
    }

    public async Task<SyncCommandDispatchResult> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured)
        {
            return SyncCommandDispatchResult.NotConfigured();
        }

        var sent = 0;
        for (var i = 0; i < _options.MaxCommandsPerRun; i++)
        {
            var claim = await ClaimNextAsync(cancellationToken);
            if (claim.Status == ClaimStatus.Empty)
            {
                return SyncCommandDispatchResult.Succeeded(sent);
            }

            if (claim.Status == ClaimStatus.Blocked)
            {
                return SyncCommandDispatchResult.Blocked(sent, claim.Error);
            }

            if (claim.Status == ClaimStatus.NotDue)
            {
                return SyncCommandDispatchResult.Waiting(sent);
            }

            var command = claim.Command!;
            SyncCommandSendResult sendResult;
            try
            {
                sendResult = await _client.SendAsync(command, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                sendResult = SyncCommandSendResult.TransientFailure(exception.GetType().Name);
            }

            await RecordResultAsync(command.Id, sendResult, cancellationToken);

            if (!sendResult.IsSuccess)
            {
                Logger.LogWarning(
                    "Sync komutu gönderilemedi. Seq={Seq}, Kalıcı={Permanent}, Hata={Error}",
                    command.Seq,
                    sendResult.IsPermanentFailure,
                    sendResult.Error);
                return sendResult.IsPermanentFailure
                    ? SyncCommandDispatchResult.Blocked(sent, sendResult.Error)
                    : SyncCommandDispatchResult.Failed(sent, sendResult.Error);
            }

            sent++;
        }

        return SyncCommandDispatchResult.Succeeded(sent, hasMore: true);
    }

    private Task<ClaimResult> ClaimNextAsync(CancellationToken cancellationToken)
    {
        return InScopeAsync(async provider =>
        {
            var repository = provider.GetRequiredService<IRepository<SyncCommand, Guid>>();
            var query = await repository.GetQueryableAsync();
            var command = await query
                .Where(x => x.TenantId == _options.TenantId &&
                            x.OrganizationUnitId == _options.OrganizationUnitId &&
                            x.Status != SyncCommandStatus.Sent)
                .OrderBy(x => x.Seq)
                .FirstOrDefaultAsync(cancellationToken);

            if (command == null)
            {
                return ClaimResult.Empty();
            }

            var events = await provider.GetRequiredService<IRepository<SyncEventOutbox, Guid>>().GetQueryableAsync();
            if (await events.AnyAsync(x => x.TenantId == _options.TenantId &&
                                           x.OrganizationUnitId == _options.OrganizationUnitId &&
                                           x.Status != SyncEventOutboxStatus.Sent &&
                                           x.BranchSeq < command.Seq, cancellationToken))
            {
                return ClaimResult.NotDue();
            }

            var now = _clock.Now;
            if (command.Status == SyncCommandStatus.DeadLettered)
            {
                if (!command.CompletedAt.HasValue || command.CompletedAt.Value + _options.DeadLetterRetryInterval > now)
                {
                    return ClaimResult.Blocked(command.LastError);
                }

                Logger.LogWarning(
                    "Dead-letter komutu yeniden deneniyor. Seq={Seq}, SonHata={Error}",
                    command.Seq,
                    command.LastError);
                command.Requeue();
            }

            if (!command.IsClaimable(now) || (command.NextAttemptAt.HasValue && command.NextAttemptAt > now))
            {
                return ClaimResult.NotDue();
            }

            command.Claim(_leaseOwner, now, _options.LeaseDuration);
            await repository.UpdateAsync(command, autoSave: true, cancellationToken);
            return ClaimResult.Claimed(command);
        }, cancellationToken);
    }

    private Task RecordResultAsync(
        Guid commandId,
        SyncCommandSendResult result,
        CancellationToken cancellationToken)
    {
        return InScopeAsync(async provider =>
        {
            var repository = provider.GetRequiredService<IRepository<SyncCommand, Guid>>();
            var command = await repository.GetAsync(commandId, cancellationToken: cancellationToken);
            var now = _clock.Now;

            if (result.IsSuccess)
            {
                command.Complete(now);
            }
            else if (result.IsPermanentFailure)
            {
                command.FailPermanent(result.Error, now);
            }
            else
            {
                command.FailTransient(
                    result.Error,
                    now,
                    _options.MaxAttempts,
                    _options.BaseRetryDelay,
                    _options.MaxRetryDelay);
            }

            await repository.UpdateAsync(command, autoSave: true, cancellationToken);
            return true;
        }, cancellationToken);
    }

    private async Task<T> InScopeAsync<T>(
        Func<IServiceProvider, Task<T>> action,
        CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var provider = scope.ServiceProvider;
        var currentTenant = provider.GetRequiredService<ICurrentTenant>();
        var currentOu = provider.GetRequiredService<ICurrentOrganizationUnit>();
        var uowManager = provider.GetRequiredService<IUnitOfWorkManager>();

        using (currentTenant.Change(_options.TenantId))
        {
            currentOu.Change(_options.OrganizationUnitId);
            using var uow = uowManager.Begin(requiresNew: true, isTransactional: true);
            var result = await action(provider);
            await uow.CompleteAsync(cancellationToken);
            return result;
        }
    }

    private enum ClaimStatus { Claimed, Empty, NotDue, Blocked }

    private sealed record ClaimResult(ClaimStatus Status, SyncCommand? Command, string? Error)
    {
        public static ClaimResult Claimed(SyncCommand command) => new(ClaimStatus.Claimed, command, null);
        public static ClaimResult Empty() => new(ClaimStatus.Empty, null, null);
        public static ClaimResult NotDue() => new(ClaimStatus.NotDue, null, null);
        public static ClaimResult Blocked(string? error) => new(ClaimStatus.Blocked, null, error);
    }
}

public sealed record SyncCommandDispatchResult(
    bool IsConfigured,
    bool IsSuccess,
    bool IsBlocked,
    bool HasMore,
    int SentCount,
    string? Error)
{
    public static SyncCommandDispatchResult NotConfigured() => new(false, false, false, false, 0, null);
    public static SyncCommandDispatchResult Succeeded(int sent, bool hasMore = false) => new(true, true, false, hasMore, sent, null);
    public static SyncCommandDispatchResult Waiting(int sent) => new(true, true, false, false, sent, null);
    public static SyncCommandDispatchResult Failed(int sent, string? error) => new(true, false, false, false, sent, error);
    public static SyncCommandDispatchResult Blocked(int sent, string? error) => new(true, false, true, false, sent, error);
}
