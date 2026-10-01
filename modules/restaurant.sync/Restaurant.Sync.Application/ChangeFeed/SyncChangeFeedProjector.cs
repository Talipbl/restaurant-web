using System;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.ChangeFeed;
using Restaurant.Sync.Entities;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Application.ChangeFeed;

/// <summary>
/// Transactional outbox sinyallerini kutuların şube/kanal akışlarına fan-out eder. Bir outbox
/// satırı tek Serializable UoW'de bütün hedeflere yazılır ve sonra işlendi işaretlenir.
/// </summary>
public class SyncChangeFeedProjector : ITransientDependency
{
    private readonly IRepository<SyncChangeOutbox, Guid> _outboxes;
    private readonly IRepository<SyncChangeFeedStream, Guid> _streams;
    private readonly IRepository<SyncChangeFeedEntry, Guid> _entries;
    private readonly IRepository<BranchBox, Guid> _boxes;
    private readonly IUnitOfWorkManager _unitOfWorks;
    private readonly IDataFilter _dataFilter;
    private readonly ICurrentTenant _currentTenant;
    private readonly IGuidGenerator _guids;
    private readonly IClock _clock;

    public SyncChangeFeedProjector(
        IRepository<SyncChangeOutbox, Guid> outboxes,
        IRepository<SyncChangeFeedStream, Guid> streams,
        IRepository<SyncChangeFeedEntry, Guid> entries,
        IRepository<BranchBox, Guid> boxes,
        IUnitOfWorkManager unitOfWorks,
        IDataFilter dataFilter,
        ICurrentTenant currentTenant,
        IGuidGenerator guids,
        IClock clock)
    {
        _outboxes = outboxes;
        _streams = streams;
        _entries = entries;
        _boxes = boxes;
        _unitOfWorks = unitOfWorks;
        _dataFilter = dataFilter;
        _currentTenant = currentTenant;
        _guids = guids;
        _clock = clock;
    }

    public async Task<int> ProcessBatchAsync(int maxCount = 100, CancellationToken cancellationToken = default)
    {
        var processed = 0;
        while (processed < maxCount && await ProcessNextAsync(cancellationToken))
        {
            processed++;
        }

        return processed;
    }

    private async Task<bool> ProcessNextAsync(CancellationToken cancellationToken)
    {
        using var uow = _unitOfWorks.Begin(
            new AbpUnitOfWorkOptions { IsTransactional = true, IsolationLevel = IsolationLevel.Serializable },
            requiresNew: true);
        using var tenantFilter = _dataFilter.Disable<IMultiTenant>();
        using var branchFilter = _dataFilter.Disable<IMultiOrganizationUnit>();

        var outboxQuery = await _outboxes.GetQueryableAsync();
        var outbox = await outboxQuery
            .Where(x => x.ProcessedAt == null)
            .OrderBy(x => x.OccurredAt)
            .ThenBy(x => x.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (outbox == null)
        {
            await uow.CompleteAsync(cancellationToken);
            return false;
        }

        using (_currentTenant.Change(outbox.TenantId))
        {
            var boxQuery = await _boxes.GetQueryableAsync();
            var organizationUnitIds = await boxQuery
                .Where(x => x.TenantId == outbox.TenantId && x.Status != BranchBoxStatus.Revoked)
                .Select(x => x.OrganizationUnitId)
                .Distinct()
                .OrderBy(x => x)
                .ToListAsync(cancellationToken);

            foreach (var organizationUnitId in organizationUnitIds)
            {
                var alreadyDelivered = await (await _entries.GetQueryableAsync()).AnyAsync(
                    x => x.OutboxId == outbox.Id && x.OrganizationUnitId == organizationUnitId,
                    cancellationToken);
                if (alreadyDelivered)
                {
                    continue;
                }

                var stream = await (await _streams.GetQueryableAsync()).FirstOrDefaultAsync(
                    x => x.TenantId == outbox.TenantId &&
                         x.OrganizationUnitId == organizationUnitId &&
                         x.Channel == outbox.Channel,
                    cancellationToken);
                if (stream == null)
                {
                    stream = new SyncChangeFeedStream(_guids.Create(), outbox.TenantId,
                        organizationUnitId, outbox.Channel, SyncChangeFeedConsts.InitialGeneration);
                    await _streams.InsertAsync(stream, autoSave: false, cancellationToken);
                }

                var sequence = stream.NextSequence();
                await _entries.InsertAsync(new SyncChangeFeedEntry(
                    _guids.Create(), outbox.TenantId, organizationUnitId, outbox.Channel,
                    sequence, outbox.Id, outbox.ProjectionKind, outbox.ProjectionId,
                    outbox.Operation, outbox.OccurredAt), autoSave: false, cancellationToken);
            }

            outbox.MarkProcessed(_clock.Now);
            await _outboxes.UpdateAsync(outbox, autoSave: false, cancellationToken);
        }

        await uow.CompleteAsync(cancellationToken);
        return true;
    }
}
