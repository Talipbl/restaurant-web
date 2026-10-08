using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Shared.Authority;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Sync;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Runtime;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;

namespace Restaurant.Sync.BranchCommands;

public class BranchCommandExecutionService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IBranchCommandClient _client;
    private readonly InventoryBranchCommandRegistry _registry;
    private readonly BranchCommandOptions _options;
    public ILogger<BranchCommandExecutionService> Logger { get; set; } = NullLogger<BranchCommandExecutionService>.Instance;

    /// <summary>Kanalın "kutu güncellenmeli" durumunun yazıldığı yer.</summary>
    public DownstreamChannelStatus ChannelStatus { get; }

    public BranchCommandExecutionService(IServiceScopeFactory scopeFactory, IBranchCommandClient client,
        InventoryBranchCommandRegistry registry, IOptions<BranchCommandOptions> options,
        DownstreamChannelStatus? channelStatus = null)
    {
        _scopeFactory = scopeFactory;
        _client = client;
        _registry = registry;
        _options = options.Value;
        ChannelStatus = channelStatus ?? new DownstreamChannelStatus();
    }

    public async Task<BranchCommandExecutionResult> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured)
            return BranchCommandExecutionResult.NotConfigured();

        var envelope = await _client.PullAsync(cancellationToken);
        if (!envelope.Accepted)
        {
            // Bulut kutunun sürümünden yeni bir protokol bildirip kutuyu reddettiyse çözüm kutu
            // yazılımını güncellemektir.
            if (!envelope.IsRevoked && envelope.ProtocolVersion > BranchCommandConsts.ProtocolVersion)
            {
                ChannelStatus.SetBoxOutdated(BranchBoxChannel.StockCommands, envelope.ProtocolVersion);
                return BranchCommandExecutionResult.Failed(SyncErrorCodes.ProtocolBoxOutdated);
            }

            return BranchCommandExecutionResult.Rejected(envelope.IsRevoked);
        }

        ChannelStatus.ClearBoxOutdated(BranchBoxChannel.StockCommands);
        if (!envelope.CommandId.HasValue)
            return BranchCommandExecutionResult.Idle();

        try
        {
            ValidateEnvelope(envelope);
            var existing = await ReadExistingAsync(envelope);
            if (existing != null && existing.Outcome != BranchCommandOutcome.RetryableFailure)
            {
                await ReportAsync(envelope.CommandId.Value, existing, cancellationToken);
                return BranchCommandExecutionResult.Succeeded();
            }

            await ExecuteAsync(envelope, cancellationToken);
            var applied = await ReadExistingAsync(envelope)
                ?? throw new BusinessException(SyncErrorCodes.BranchCommandInvalidPayload);
            await ReportAsync(envelope.CommandId.Value, applied, cancellationToken);
            return BranchCommandExecutionResult.Succeeded();
        }
        catch (BusinessException exception)
        {
            var failed = await RecordFailureAsync(envelope, BranchCommandOutcome.Rejected,
                exception.Code ?? SyncErrorCodes.BranchCommandInvalidPayload, exception.Message);
            await ReportAsync(envelope.CommandId.Value, failed, cancellationToken);
            return BranchCommandExecutionResult.Failed(exception.Code);
        }
        catch (AbpAuthorizationException exception)
        {
            var failed = await RecordFailureAsync(envelope, BranchCommandOutcome.Rejected,
                SyncErrorCodes.BranchCommandScopeMismatch, exception.Message);
            await ReportAsync(envelope.CommandId.Value, failed, cancellationToken);
            return BranchCommandExecutionResult.Failed(SyncErrorCodes.BranchCommandScopeMismatch);
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Branch komutu uygulanamadı. CommandId={CommandId}", envelope.CommandId);
            var current = await ReadExistingAsync(envelope);
            // Yerel işlem başarıyla commit edilip yalnız sonuç HTTP çağrısı başarısız olmuşsa
            // komutu yeniden çalıştırma. Cloud aynı teslimi tekrarladığında inbox sonucu replay edilir.
            if (current?.Outcome == BranchCommandOutcome.AwaitingReplay)
                return BranchCommandExecutionResult.Failed(exception.GetType().Name);
            var attempts = (current?.AttemptCount ?? 0) + 1;
            var outcome = attempts >= _options.MaxAttempts
                ? BranchCommandOutcome.ManualIntervention
                : BranchCommandOutcome.RetryableFailure;
            var next = outcome == BranchCommandOutcome.RetryableFailure
                ? DateTime.UtcNow.Add(CalculateBackoff(attempts))
                : (DateTime?)null;
            var failed = await RecordFailureAsync(envelope, outcome,
                SyncErrorCodes.ReplayExecutionFailed, exception.GetType().Name, next);
            await ReportAsync(envelope.CommandId.Value, failed, cancellationToken);
            return BranchCommandExecutionResult.Failed(SyncErrorCodes.ReplayExecutionFailed);
        }
    }

    private async Task ExecuteAsync(BranchCommandEnvelopeDto envelope, CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        using (services.GetRequiredService<ICurrentTenant>().Change(envelope.TenantId))
        {
            services.GetRequiredService<ICurrentOrganizationUnit>().Change(envelope.OrganizationUnitId);
            using var authority = services.GetRequiredService<IWriteAuthorityContext>()
                .Change(WriteAuthority.Branch(envelope.OrganizationUnitId));
            using var commandContext = BranchCommandExecutionContext.Change(
                envelope.CommandId!.Value, envelope.AggregateId, DateTime.UtcNow);
            using var principal = services.GetRequiredService<ICurrentPrincipalAccessor>()
                .Change(await BuildPrincipalAsync(services, envelope));
            using var uow = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
            var repository = services.GetRequiredService<IRepository<BranchCommandInbox, Guid>>();
            var inbox = await repository.FindAsync(x =>
                x.BoxId == envelope.BoxId && x.CommandId == envelope.CommandId, cancellationToken: cancellationToken);
            if (inbox == null)
            {
                inbox = NewInbox(envelope, DateTime.UtcNow);
                await repository.InsertAsync(inbox, autoSave: true, cancellationToken);
            }
            else
            {
                if (!string.Equals(inbox.EnvelopeHash, envelope.PayloadHash, StringComparison.Ordinal))
                    throw new BusinessException(SyncErrorCodes.BranchCommandEnvelopeConflict);
                inbox.BeginRetry(DateTime.UtcNow);
                await repository.UpdateAsync(inbox, autoSave: true, cancellationToken);
            }
            await _registry.ExecuteAsync(services, envelope);
            inbox.Complete(DateTime.UtcNow, replayCommandId: null);
            await repository.UpdateAsync(inbox, autoSave: false, cancellationToken);
            await uow.CompleteAsync(cancellationToken);
        }
    }

    private async Task<ClaimsPrincipal> BuildPrincipalAsync(IServiceProvider services, BranchCommandEnvelopeDto envelope)
    {
        if (!envelope.ActorUserId.HasValue)
            throw new AbpAuthorizationException();
        // İşçi iş birimi açmaz. Açılmazsa her GetQueryableAsync kendi geçici iş birimini kapatıp
        // döner ve sorgu kapanmış bağlamda ObjectDisposedException verir: hiçbir komut çalışmaz.
        using var uow = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: false);
        var users = await services.GetRequiredService<IRepository<IdentityUser, Guid>>().GetQueryableAsync();
        var user = await users.Include(x => x.Roles).Include(x => x.OrganizationUnits)
            .SingleOrDefaultAsync(x => x.Id == envelope.ActorUserId.Value);
        if (user == null || !user.IsActive || user.TenantId != envelope.TenantId)
            throw new AbpAuthorizationException();
        var ous = await services.GetRequiredService<IRepository<OrganizationUnit, Guid>>().GetQueryableAsync();
        var branch = await ous.SingleOrDefaultAsync(x => x.Id == envelope.OrganizationUnitId);
        if (branch == null)
            throw new AbpAuthorizationException();
        var allowedOuIds = await ous
            .Where(x => x.Id == branch.Id || branch.Code.StartsWith(x.Code + "."))
            .Select(x => x.Id)
            .ToListAsync();
        if (!user.OrganizationUnits.Any(x => allowedOuIds.Contains(x.OrganizationUnitId)))
            throw new AbpAuthorizationException();
        var roleIds = user.Roles.Select(x => x.RoleId).ToList();
        var roles = await services.GetRequiredService<IRepository<IdentityRole, Guid>>()
            .GetListAsync(x => roleIds.Contains(x.Id));
        var claims = new List<Claim>
        {
            new(AbpClaimTypes.UserId, user.Id.ToString()),
            new(AbpClaimTypes.UserName, user.UserName)
        };
        if (user.TenantId.HasValue)
            claims.Add(new Claim(AbpClaimTypes.TenantId, user.TenantId.Value.ToString()));
        claims.AddRange(roles.Select(x => new Claim(AbpClaimTypes.Role, x.Name)));
        await uow.CompleteAsync();
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "BranchCommand", AbpClaimTypes.UserName, AbpClaimTypes.Role));
    }

    private async Task<BranchCommandInbox?> ReadExistingAsync(BranchCommandEnvelopeDto envelope)
    {
        using var scope = _scopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        using (services.GetRequiredService<ICurrentTenant>().Change(envelope.TenantId))
        {
            services.GetRequiredService<ICurrentOrganizationUnit>().Change(envelope.OrganizationUnitId);
            using var uow = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: false);
            var result = await services.GetRequiredService<IRepository<BranchCommandInbox, Guid>>()
                .FindAsync(x => x.BoxId == envelope.BoxId && x.CommandId == envelope.CommandId);
            if (result != null && !string.Equals(result.EnvelopeHash, envelope.PayloadHash, StringComparison.Ordinal))
                throw new BusinessException(SyncErrorCodes.BranchCommandEnvelopeConflict);
            await uow.CompleteAsync();
            return result;
        }
    }

    private async Task<BranchCommandInbox> RecordFailureAsync(BranchCommandEnvelopeDto envelope,
        BranchCommandOutcome outcome, string errorCode, string? summary, DateTime? nextAttemptAt = null)
    {
        using var scope = _scopeFactory.CreateScope();
        var services = scope.ServiceProvider;
        using (services.GetRequiredService<ICurrentTenant>().Change(envelope.TenantId))
        {
            services.GetRequiredService<ICurrentOrganizationUnit>().Change(envelope.OrganizationUnitId);
            using var uow = services.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
            var repository = services.GetRequiredService<IRepository<BranchCommandInbox, Guid>>();
            var inbox = await repository.FindAsync(x => x.BoxId == envelope.BoxId && x.CommandId == envelope.CommandId);
            var isNew = inbox == null;
            inbox ??= NewInbox(envelope, DateTime.UtcNow);
            inbox.Fail(outcome, DateTime.UtcNow, errorCode, summary, nextAttemptAt);
            if (isNew)
                await repository.InsertAsync(inbox, autoSave: true);
            else
                await repository.UpdateAsync(inbox, autoSave: true);
            await uow.CompleteAsync();
            return inbox;
        }
    }

    private async Task ReportAsync(Guid commandId, BranchCommandInbox inbox, CancellationToken cancellationToken) =>
        await _client.ReportAsync(new ReportBranchCommandOutcomeDto
        {
            CommandId = commandId,
            Outcome = inbox.Outcome,
            ErrorCode = inbox.ErrorCode,
            ErrorSummary = inbox.ErrorSummary,
            NextAttemptAt = inbox.NextAttemptAt,
            ReplayCommandId = inbox.ReplayCommandId
        }, cancellationToken);

    private void ValidateEnvelope(BranchCommandEnvelopeDto envelope)
    {
        if (envelope.ProtocolVersion != BranchCommandConsts.ProtocolVersion ||
            envelope.OrganizationUnitId != _options.OrganizationUnitId ||
            envelope.TenantId != _options.TenantId || envelope.CommandId == Guid.Empty ||
            envelope.ExpiresAt.HasValue && envelope.ExpiresAt <= DateTime.UtcNow)
            throw new BusinessException(SyncErrorCodes.BranchCommandScopeMismatch);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(envelope.PayloadJson)));
        if (!string.Equals(hash, envelope.PayloadHash, StringComparison.OrdinalIgnoreCase))
            throw new BusinessException(SyncErrorCodes.BranchCommandEnvelopeConflict);
    }

    private static BranchCommandInbox NewInbox(BranchCommandEnvelopeDto envelope, DateTime now) =>
        new(Guid.NewGuid(), envelope.TenantId, envelope.OrganizationUnitId, envelope.BoxId,
            envelope.CommandId!.Value, envelope.Sequence, envelope.PayloadHash, now);

    private TimeSpan CalculateBackoff(int attempts)
    {
        var multiplier = 1 << Math.Min(Math.Max(attempts - 1, 0), 8);
        return TimeSpan.FromTicks(Math.Min(_options.BaseRetryDelay.Ticks * multiplier, _options.MaxRetryDelay.Ticks));
    }
}

public sealed record BranchCommandExecutionResult(bool IsConfigured, bool IsSuccess, bool IsIdle, bool IsRevoked, string? Error)
{
    public static BranchCommandExecutionResult NotConfigured() => new(false, false, true, false, null);
    public static BranchCommandExecutionResult Idle() => new(true, true, true, false, null);
    public static BranchCommandExecutionResult Succeeded() => new(true, true, false, false, null);
    public static BranchCommandExecutionResult Rejected(bool revoked) => new(true, false, false, revoked, SyncErrorCodes.BranchCommandTargetUnavailable);
    public static BranchCommandExecutionResult Failed(string? error) => new(true, false, false, false, error);
}
