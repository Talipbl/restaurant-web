using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Entities;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Application.ChangeFeed;

public class SyncChangeFeedRetentionOptions
{
    public TimeSpan MinimumAge { get; set; } = TimeSpan.FromDays(30);
    public TimeSpan ActiveBoxWindow { get; set; } = TimeSpan.FromDays(30);
}

/// <summary>
/// Aktif kutuların tamamının onayladığı ve asgari yaşını doldurmuş feed satırlarını temizler.
/// Eski bir kutu geri dönerse stream watermark'ı tam snapshot zorunluluğunu görünür kılar.
/// </summary>
public class SyncChangeFeedRetentionService : ITransientDependency
{
    private readonly IRepository<SyncChangeFeedStream, Guid> _streams;
    private readonly IRepository<SyncChangeFeedEntry, Guid> _entries;
    private readonly IRepository<SyncChangeFeedCheckpoint, Guid> _checkpoints;
    private readonly IRepository<SyncChangeOutbox, Guid> _outboxes;
    private readonly IRepository<BranchBox, Guid> _boxes;
    private readonly IUnitOfWorkManager _unitOfWorks;
    private readonly IDataFilter _dataFilter;
    private readonly IClock _clock;
    private readonly SyncChangeFeedRetentionOptions _options;

    public SyncChangeFeedRetentionService(
        IRepository<SyncChangeFeedStream, Guid> streams,
        IRepository<SyncChangeFeedEntry, Guid> entries,
        IRepository<SyncChangeFeedCheckpoint, Guid> checkpoints,
        IRepository<SyncChangeOutbox, Guid> outboxes,
        IRepository<BranchBox, Guid> boxes,
        IUnitOfWorkManager unitOfWorks,
        IDataFilter dataFilter,
        IClock clock,
        IOptions<SyncChangeFeedRetentionOptions> options)
    {
        _streams = streams;
        _entries = entries;
        _checkpoints = checkpoints;
        _outboxes = outboxes;
        _boxes = boxes;
        _unitOfWorks = unitOfWorks;
        _dataFilter = dataFilter;
        _clock = clock;
        _options = options.Value;
    }

    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        using var uow = _unitOfWorks.Begin(requiresNew: true, isTransactional: true);
        using var tenantFilter = _dataFilter.Disable<IMultiTenant>();
        using var branchFilter = _dataFilter.Disable<IMultiOrganizationUnit>();

        var now = _clock.Now;
        var activeSince = now - _options.ActiveBoxWindow;
        var deleteBefore = now - _options.MinimumAge;
        var streams = await (await _streams.GetQueryableAsync())
            .OrderBy(x => x.Id)
            .ToListAsync(cancellationToken);
        var deleted = 0;

        foreach (var stream in streams)
        {
            var activeBoxIds = await (await _boxes.GetQueryableAsync())
                .Where(x => x.TenantId == stream.TenantId &&
                            x.OrganizationUnitId == stream.OrganizationUnitId &&
                            x.Status != BranchBoxStatus.Revoked &&
                            x.LastSeenAt != null && x.LastSeenAt >= activeSince)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);

            long acknowledgedThrough;
            if (activeBoxIds.Count == 0)
            {
                acknowledgedThrough = stream.LastSequence;
            }
            else
            {
                var acknowledgements = await (await _checkpoints.GetQueryableAsync())
                    .Where(x => x.TenantId == stream.TenantId &&
                                x.OrganizationUnitId == stream.OrganizationUnitId &&
                                x.Channel == stream.Channel &&
                                x.Generation == stream.Generation &&
                                activeBoxIds.Contains(x.BoxId))
                    .Select(x => new { x.BoxId, x.LastAcknowledgedSequence })
                    .ToListAsync(cancellationToken);

                acknowledgedThrough = activeBoxIds
                    .Select(boxId => acknowledgements
                        .Where(x => x.BoxId == boxId)
                        .Select(x => x.LastAcknowledgedSequence)
                        .DefaultIfEmpty(0)
                        .Max())
                    .Min();
            }

            if (acknowledgedThrough < stream.MinRetainedSequence)
            {
                continue;
            }

            deleted += await (await _entries.GetQueryableAsync())
                .Where(x => x.TenantId == stream.TenantId &&
                            x.OrganizationUnitId == stream.OrganizationUnitId &&
                            x.Channel == stream.Channel &&
                            x.Sequence <= acknowledgedThrough &&
                            x.OccurredAt < deleteBefore)
                .ExecuteDeleteAsync(cancellationToken);

            var firstRemaining = await (await _entries.GetQueryableAsync())
                .Where(x => x.TenantId == stream.TenantId &&
                            x.OrganizationUnitId == stream.OrganizationUnitId &&
                            x.Channel == stream.Channel)
                .OrderBy(x => x.Sequence)
                .Select(x => (long?)x.Sequence)
                .FirstOrDefaultAsync(cancellationToken);
            stream.AdvanceRetention(firstRemaining ?? stream.LastSequence + 1);
            await _streams.UpdateAsync(stream, autoSave: false, cancellationToken);
        }

        // Feed satırı OutboxId'yi yalnız idempotency anahtarı olarak taşır; fiziksel FK yoktur.
        // İşlenmiş outbox'ı aynı yaş sınırında temizlemek bu yüzden tekrar oynatmayı bozmaz.
        deleted += await (await _outboxes.GetQueryableAsync())
            .Where(x => x.ProcessedAt != null && x.ProcessedAt < deleteBefore)
            .ExecuteDeleteAsync(cancellationToken);

        await uow.CompleteAsync(cancellationToken);
        return deleted;
    }
}
