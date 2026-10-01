using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.ChangeFeed;
using Restaurant.Sync.Entities;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Timing;

namespace Restaurant.Sync.Application.ChangeFeed;

public class SyncChangeFeedReader : ITransientDependency
{
    public const int MaxBatchSize = 500;

    private readonly IRepository<SyncChangeFeedStream, Guid> _streams;
    private readonly IRepository<SyncChangeFeedEntry, Guid> _entries;
    private readonly IRepository<SyncChangeFeedCheckpoint, Guid> _checkpoints;
    private readonly IDataFilter _dataFilter;
    private readonly IGuidGenerator _guids;
    private readonly IClock _clock;

    public SyncChangeFeedReader(
        IRepository<SyncChangeFeedStream, Guid> streams,
        IRepository<SyncChangeFeedEntry, Guid> entries,
        IRepository<SyncChangeFeedCheckpoint, Guid> checkpoints,
        IDataFilter dataFilter,
        IGuidGenerator guids,
        IClock clock)
    {
        _streams = streams;
        _entries = entries;
        _checkpoints = checkpoints;
        _dataFilter = dataFilter;
        _guids = guids;
        _clock = clock;
    }

    public async Task<SyncChangeFeedPage> ReadAsync(Guid? tenantId, Guid organizationUnitId,
        Guid boxId, SyncChangeFeedChannel channel, Guid? requestedGeneration,
        long? afterSequence, CancellationToken cancellationToken = default)
    {
        using var branchFilter = _dataFilter.Disable<IMultiOrganizationUnit>();

        var stream = await (await _streams.GetQueryableAsync()).FirstOrDefaultAsync(
            x => x.TenantId == tenantId && x.OrganizationUnitId == organizationUnitId && x.Channel == channel,
            cancellationToken);
        if (stream == null)
        {
            stream = new SyncChangeFeedStream(_guids.Create(), tenantId, organizationUnitId,
                channel, SyncChangeFeedConsts.InitialGeneration);
            await _streams.InsertAsync(stream, autoSave: true, cancellationToken);
        }

        var impossibleCursor = afterSequence.HasValue && afterSequence.Value > stream.LastSequence;
        if (requestedGeneration.HasValue && requestedGeneration.Value == stream.Generation &&
            afterSequence.HasValue && !impossibleCursor)
        {
            await AcknowledgeAsync(tenantId, organizationUnitId, boxId, channel, stream.Generation,
                afterSequence.Value, cancellationToken);
        }

        var resetRequired = requestedGeneration.HasValue && requestedGeneration.Value != stream.Generation ||
            afterSequence.HasValue && afterSequence.Value < stream.MinRetainedSequence - 1 ||
            impossibleCursor;
        var fullSnapshot = !requestedGeneration.HasValue || !afterSequence.HasValue || resetRequired;
        if (fullSnapshot)
        {
            return new SyncChangeFeedPage(stream.Generation, stream.MinRetainedSequence,
                stream.LastSequence, resetRequired, true, false, Array.Empty<SyncChangeFeedEntry>());
        }

        var cursor = afterSequence!.Value;
        var query = (await _entries.GetQueryableAsync())
            .Where(x => x.TenantId == tenantId && x.OrganizationUnitId == organizationUnitId &&
                        x.Channel == channel && x.Sequence > cursor)
            .OrderBy(x => x.Sequence);
        var rows = await query.Take(MaxBatchSize + 1).ToListAsync(cancellationToken);
        var hasMore = rows.Count > MaxBatchSize;
        if (hasMore)
        {
            rows.RemoveAt(rows.Count - 1);
        }

        // Backfill veya operasyonel nesil yenileme sinyali payload taşımaz. Tam snapshot o anki
        // projection'ı kurduğu için sinyalden sonra oluşmuş satırları da kapsar ve cursor güvenle
        // akışın sonuna ilerletilebilir.
        if (rows.Any(x => x.Operation == SyncChangeFeedOperation.ResetRequired))
        {
            return new SyncChangeFeedPage(stream.Generation, stream.MinRetainedSequence,
                stream.LastSequence, true, true, false, Array.Empty<SyncChangeFeedEntry>());
        }

        var toSequence = hasMore && rows.Count > 0 ? rows[^1].Sequence : stream.LastSequence;
        return new SyncChangeFeedPage(stream.Generation, stream.MinRetainedSequence, toSequence,
            false, false, hasMore, rows);
    }

    private async Task AcknowledgeAsync(Guid? tenantId, Guid organizationUnitId, Guid boxId,
        SyncChangeFeedChannel channel, Guid generation, long sequence,
        CancellationToken cancellationToken)
    {
        var checkpoint = await (await _checkpoints.GetQueryableAsync()).FirstOrDefaultAsync(
            x => x.TenantId == tenantId && x.OrganizationUnitId == organizationUnitId &&
                 x.BoxId == boxId && x.Channel == channel, cancellationToken);
        if (checkpoint == null)
        {
            checkpoint = new SyncChangeFeedCheckpoint(_guids.Create(), tenantId,
                organizationUnitId, boxId, channel, generation, _clock.Now);
            checkpoint.Acknowledge(generation, sequence, _clock.Now);
            await _checkpoints.InsertAsync(checkpoint, autoSave: false, cancellationToken);
            return;
        }

        checkpoint.Acknowledge(generation, sequence, _clock.Now);
        await _checkpoints.UpdateAsync(checkpoint, autoSave: false, cancellationToken);
    }
}

public sealed record SyncChangeFeedPage(Guid Generation, long MinAvailableSequence,
    long ToSequence, bool ResetRequired, bool IsFullSnapshot, bool HasMore,
    IReadOnlyList<SyncChangeFeedEntry> Entries);
