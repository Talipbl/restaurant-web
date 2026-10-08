using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Restaurant.Devices.ChannelHealth;
using Restaurant.Devices.Identity;
using Restaurant.Shared.Data;
using Restaurant.Sync.Definition;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Runtime;

/// <summary>Tanım kanalının parçalı indirme, bütünlük doğrulaması ve atomik uygulama motoru.</summary>
public class DefinitionSyncService : ISingletonDependency
{
    private static readonly SemaphoreSlim ExecutionLock = new(1, 1);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly DefinitionSyncOptions _options;
    private readonly IDefinitionSyncClient _client;
    private readonly IBranchBoxIdentityStore _identityStore;
    private readonly DownstreamChannelStatus _channelStatus;
    private readonly IBranchBoxSoftwareVersionProvider _softwareVersion;
    public ILogger<DefinitionSyncService> Logger { get; set; } = NullLogger<DefinitionSyncService>.Instance;

    public DefinitionSyncService(
        IServiceScopeFactory scopeFactory,
        IOptions<DefinitionSyncOptions> options,
        IDefinitionSyncClient client,
        IBranchBoxIdentityStore identityStore,
        DownstreamChannelStatus channelStatus,
        IBranchBoxSoftwareVersionProvider softwareVersion)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _client = client;
        _identityStore = identityStore;
        _channelStatus = channelStatus;
        _softwareVersion = softwareVersion;
    }

    public async Task<DefinitionSyncResult> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        await ExecutionLock.WaitAsync(cancellationToken);
        try
        {
            if (!_options.IsConfigured)
            {
                return DefinitionSyncResult.NotConfigured();
            }

            var identity = await _identityStore.ReadAsync(cancellationToken);
            if (identity == null)
            {
                return DefinitionSyncResult.NotConfigured();
            }

            if (identity.IsRevoked)
            {
                return DefinitionSyncResult.Rejected(true);
            }

            try
            {
                var knownHash = await InScopeAsync(async provider =>
                {
                    var state = await FindStateAsync(provider);

                    // Kutunun yazılım sürümü değiştiyse "bilinen özet yok" gider: bulut tam veriyi gönderir,
                    // önceki sürümün tanımayıp atladığı kayıtlar bu turla gelir.
                    return state == null || state.IsSoftwareVersionChanged(_softwareVersion.Version)
                        ? null
                        : state.AppliedHash;
                });

                var first = await _client.FetchAsync(knownHash, null, 0, cancellationToken);

                if (!first.Accepted)
                {
                    if (first.IsRevoked)
                    {
                        await _identityStore.MarkRevokedAsync(first.ServerTime, cancellationToken);
                    }

                    var isProtocolMismatch = !first.IsRevoked
                        && first.ProtocolVersion != DefinitionSyncConsts.ProtocolVersion;

                    // Bulut kutunun sürümünden yeni bir protokol bildirip kutuyu reddettiyse çözüm
                    // kutu yazılımını güncellemektir.
                    var isBoxOutdated = isProtocolMismatch
                        && first.ProtocolVersion > DefinitionSyncConsts.ProtocolVersion;
                    var reason = first.IsRevoked
                        ? "Kutu iptal edilmiş"
                        : isProtocolMismatch
                            ? $"Sözleşme sürümü uyuşmuyor (kutu {DefinitionSyncConsts.ProtocolVersion}, bulut {first.ProtocolVersion})"
                            : "Kutu tanınmadı";

                    if (isBoxOutdated)
                    {
                        reason += "; kutu yazılımı güncellenmeli";
                        _channelStatus.SetBoxOutdated(BranchBoxChannel.Definitions, first.ProtocolVersion);
                    }

                    await RecordFailureAsync(reason);
                    Logger.LogError("Reçete/tanım senkronu reddedildi: {Reason}", reason);
                    return DefinitionSyncResult.Rejected(first.IsRevoked, isProtocolMismatch, reason, isBoxOutdated);
                }

                _channelStatus.ClearBoxOutdated(BranchBoxChannel.Definitions);

                if (!first.IsEnabled)
                {
                    // Aktivasyondan önce biriken hata temizlenmezse kapalı kanal
                    // sonsuza dek arızalı kalır (bkz. ConfigurationSyncService).
                    await ClearFailureAsync();

                    return DefinitionSyncResult.Disabled();
                }

                if (first.IsUnchanged)
                {
                    await RecordUnchangedAsync();
                    return DefinitionSyncResult.Succeeded(0);
                }

                using var buffer = new MemoryStream();
                await buffer.WriteAsync(first.Content, cancellationToken);

                for (var index = 1; index < first.BatchCount; index++)
                {
                    var batch = await _client.FetchAsync(null, first.Hash, index, cancellationToken);
                    if (!batch.Accepted || batch.ResetRequired
                        || batch.BatchIndex != index
                        || batch.BatchCount != first.BatchCount
                        || !string.Equals(batch.Hash, first.Hash, StringComparison.Ordinal))
                    {
                        throw new BusinessException(SyncErrorCodes.DefinitionSnapshotChanged);
                    }

                    await buffer.WriteAsync(batch.Content, cancellationToken);
                }

                var bytes = buffer.ToArray();
                var actualHash = DefinitionSnapshotSerializer.ComputeHash(bytes);
                if (!string.Equals(actualHash, first.Hash, StringComparison.Ordinal))
                {
                    throw new BusinessException(SyncErrorCodes.DefinitionHashMismatch)
                        .WithData("Expected", first.Hash)
                        .WithData("Actual", actualHash);
                }

                var content = DefinitionSnapshotSerializer.Deserialize(bytes);
                var applied = await ApplyAndAdvanceAsync(content, identity.BoxId, first.Version, first.Hash, cancellationToken);
                return DefinitionSyncResult.Succeeded(applied);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await RecordFailureAsync(ex.Message);
                Logger.LogError(ex, "Reçete/tanım senkronu başarısız oldu; watermark ilerletilmedi.");
                return DefinitionSyncResult.Failed(ex.Message);
            }
        }
        finally
        {
            ExecutionLock.Release();
        }
    }

    private Task<int> ApplyAndAdvanceAsync(
        DefinitionSnapshotContentDto content,
        Guid branchBoxId,
        DateTime version,
        string hash,
        CancellationToken cancellationToken) =>
        InScopeAsync(async provider =>
        {
            var applier = provider.GetRequiredService<IDefinitionSnapshotApplier>();
            var clock = provider.GetRequiredService<IClock>();
            var state = await GetOrCreateStateAsync(provider);
            var applied = await applier.ApplyAsync(content, branchBoxId, cancellationToken);
            state.RecordSuccess(clock.Now, version, hash);
            state.RecordSoftwareVersion(_softwareVersion.Version);
            await provider.GetRequiredService<IRepository<DefinitionSyncState, Guid>>()
                .UpdateAsync(state, autoSave: true, cancellationToken);
            return applied;
        });

    private Task RecordUnchangedAsync() => InScopeAsync(async provider =>
    {
        var state = await GetOrCreateStateAsync(provider);
        state.RecordUnchanged(provider.GetRequiredService<IClock>().Now);
        await provider.GetRequiredService<IRepository<DefinitionSyncState, Guid>>()
            .UpdateAsync(state, autoSave: true);
        return 0;
    });

    private Task ClearFailureAsync() => InScopeAsync(async provider =>
    {
        var state = await FindStateAsync(provider);

        if (state == null || !state.ClearFailure())
        {
            return 0;
        }

        await provider.GetRequiredService<IRepository<DefinitionSyncState, Guid>>()
            .UpdateAsync(state, autoSave: true);
        return 0;
    });

    private Task RecordFailureAsync(string error) => InScopeAsync(async provider =>
    {
        var state = await GetOrCreateStateAsync(provider);
        state.RecordFailure(provider.GetRequiredService<IClock>().Now, error);
        await provider.GetRequiredService<IRepository<DefinitionSyncState, Guid>>()
            .UpdateAsync(state, autoSave: true);
        return 0;
    });

    private async Task<DefinitionSyncState?> FindStateAsync(IServiceProvider provider)
    {
        var repository = provider.GetRequiredService<IRepository<DefinitionSyncState, Guid>>();
        var query = await repository.GetQueryableAsync();
        return query.FirstOrDefault(x => x.OrganizationUnitId == _options.OrganizationUnitId);
    }

    private async Task<DefinitionSyncState> GetOrCreateStateAsync(IServiceProvider provider)
    {
        var existing = await FindStateAsync(provider);
        if (existing != null)
        {
            return existing;
        }

        return await provider.GetRequiredService<IRepository<DefinitionSyncState, Guid>>()
            .InsertAsync(new DefinitionSyncState(Guid.NewGuid(), _options.OrganizationUnitId), autoSave: true);
    }

    private async Task<T> InScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        using var scope = _scopeFactory.CreateScope();
        var provider = scope.ServiceProvider;
        using (provider.GetRequiredService<ICurrentTenant>().Change(_options.TenantId))
        {
            provider.GetRequiredService<ICurrentOrganizationUnit>().Change(_options.OrganizationUnitId);
            // Uygulama ile sürüm ilerletme tek transaction'da (bkz. CatalogSyncService.InScopeAsync).
            using var uow = provider.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
            var result = await action(provider);
            await uow.CompleteAsync();
            return result;
        }
    }
}

public class DefinitionSyncResult
{
    public bool IsConfigured { get; private init; } = true;
    public bool IsSuccess { get; private init; }
    public bool IsDisabled { get; private init; }
    public bool IsRevoked { get; private init; }
    public bool IsProtocolMismatch { get; private init; }

    /// <summary>Bulut kutunun sürümünden yeni bir protokol konuşuyor; çözüm kutu yazılımını güncellemektir.</summary>
    public bool IsBoxOutdated { get; private init; }

    public string? ErrorCode => IsBoxOutdated ? SyncErrorCodes.ProtocolBoxOutdated : null;

    public int AppliedRecordCount { get; private init; }
    public string? Error { get; private init; }

    public static DefinitionSyncResult NotConfigured() => new() { IsConfigured = false };
    public static DefinitionSyncResult Disabled() => new() { IsSuccess = true, IsDisabled = true };
    public static DefinitionSyncResult Rejected(
        bool revoked, bool protocolMismatch = false, string? error = null, bool boxOutdated = false) => new()
    {
        IsRevoked = revoked,
        IsProtocolMismatch = protocolMismatch,
        IsBoxOutdated = boxOutdated,
        Error = error
    };
    public static DefinitionSyncResult Succeeded(int count) => new() { IsSuccess = true, AppliedRecordCount = count };
    public static DefinitionSyncResult Failed(string error) => new() { Error = error };
}
