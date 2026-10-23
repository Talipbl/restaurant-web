using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Restaurant.Devices.Services;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;
using Restaurant.Sync.Services;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Tests.Events.Ingest;

/// <summary>
/// Bulut alımı testlerinin ortak kurulumu: kiracı, şube, kutu (kimlik bilgisiyle) ve şube kullanıcısı.
/// Olay gövdesi, domain nesnesinden EF modeli üzerinden üretilir; nesne veritabanına yazılmaz.
/// </summary>
public abstract class SyncEventIngestTestBase : SyncIntegrationTestBase
{
    protected sealed record Box(Guid TenantId, Guid BranchId, Guid BoxId, string Credential, Guid UserId);

    protected ISyncEventAppService Ingest => GetRequiredService<ISyncEventAppService>();

    protected async Task<Box> ArrangeBoxAsync(Guid? tenantId = null, bool activeUser = true)
    {
        var tenant = tenantId ?? Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        Guid boxId = default;
        var credential = string.Empty;

        using (GetRequiredService<ICurrentTenant>().Change(tenant))
        {
            await WithUow(async () =>
            {
                await GetRequiredService<OrganizationUnitManager>().CreateAsync(
                    new OrganizationUnit(branchId, $"Olay şubesi {branchId:N}", tenantId: tenant));
                var user = new IdentityUser(userId, $"olay-{userId:N}", $"{userId:N}@test.local", tenant);
                user.AddOrganizationUnit(branchId);
                user.SetIsActive(activeUser);
                await GetRequiredService<IRepository<IdentityUser, Guid>>().InsertAsync(user, autoSave: true);
                boxId = (await GetRequiredService<BranchBoxManager>().CreateAsync(branchId, $"Olay kutusu {branchId:N}")).Id;
            });

            await WithUnfilteredUow(async () =>
            {
                var manager = GetRequiredService<BranchBoxManager>();
                var token = await manager.IssueEnrollmentTokenAsync(boxId);
                credential = (await manager.EnrollAsync(boxId, token)).Credential;
                await ActivateBoxForTestAsync(boxId);
            });
        }

        return new Box(tenant, branchId, boxId, credential, userId);
    }

    /// <summary>Nesnenin EF satır biçimindeki durumu; kiracı ve istenen alanlar gövdede değiştirilir.</summary>
    protected async Task<BootstrapRow> BodyAsync(object entity, Guid tenantId, IDictionary<string, object?>? overrides = null)
    {
        BootstrapRow row = null!;
        await WithUow(async () =>
        {
            var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(ServiceProvider, entity.GetType());
            var entry = dbContext.Entry(entity);
            row = BootstrapRowSerializer.ToRow(entry);
            entry.State = Microsoft.EntityFrameworkCore.EntityState.Detached;
        });

        if (row.Values.ContainsKey("TenantId"))
        {
            row.Values["TenantId"] = JsonSerializer.SerializeToElement<Guid?>(tenantId);
        }

        foreach (var (name, value) in overrides ?? new Dictionary<string, object?>())
        {
            row.Values[name] = JsonSerializer.SerializeToElement(value, BootstrapJson.Options);
        }

        return row;
    }

    protected static SubmitSyncEventDto Event(
        Box box,
        string eventType,
        Guid aggregateId,
        long seq,
        BootstrapRow body,
        Guid? eventId = null,
        Guid? actorUserId = null,
        Guid? causationId = null,
        Guid? branchId = null)
    {
        var @event = new SyncEvent
        {
            Envelope = new SyncEventEnvelope
            {
                EventId = eventId ?? Guid.NewGuid(),
                StreamId = $"{eventType}/{aggregateId}",
                StreamSeq = seq,
                EventType = eventType,
                SchemaVersion = 1,
                OccurredAt = DateTime.UtcNow,
                BoxId = box.BoxId,
                TenantId = box.TenantId,
                OrganizationUnitId = branchId ?? box.BranchId,
                ActorUserId = actorUserId ?? box.UserId,
                PayloadHash = SyncEventPayloadHasher.Compute(body),
                CausationId = causationId
            },
            Body = body
        };

        return HttpSyncEventClient.ToRequest(@event, box.Credential);
    }

    /// <summary>Buluttaki kayıt; kiracı bağlamı açık, şube ve soft delete filtreleri kapalı.</summary>
    protected async Task<TEntity?> CloudAsync<TEntity>(Guid tenantId, Guid id)
        where TEntity : class, IEntity<Guid>
    {
        TEntity? result = null;
        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
        using (GetRequiredService<IDataFilter>().Disable<ISoftDelete>())
        {
            await WithUnfilteredUow(async () =>
                result = await GetRequiredService<IReadOnlyRepository<TEntity, Guid>>().FindAsync(id, includeDetails: true));
        }

        return result;
    }

    protected async Task<List<SyncException>> FlagsAsync(Guid tenantId, Guid aggregateId)
    {
        List<SyncException> result = null!;
        using (GetRequiredService<ICurrentTenant>().Change(tenantId))
        {
            await WithUnfilteredUow(async () =>
                result = await GetRequiredService<IRepository<SyncException, Guid>>()
                    .GetListAsync(x => x.AggregateId == aggregateId));
        }

        return result;
    }

    protected async Task WithUow(Func<Task> action)
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        await action();
        await uow.CompleteAsync();
    }

    protected async Task WithUnfilteredUow(Func<Task> action)
    {
        using var disabled = GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>();
        await WithUow(action);
    }
}
