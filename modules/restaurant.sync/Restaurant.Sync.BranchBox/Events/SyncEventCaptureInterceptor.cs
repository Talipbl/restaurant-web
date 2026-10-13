using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Data;
using Restaurant.Shared.Sync;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Outbox;
using Volo.Abp;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Timing;
using Volo.Abp.Uow;
using Volo.Abp.Users;

namespace Restaurant.Sync.Events;

/// <summary>
/// Kutuda, yukarı akan bir aggregate (ya da owned çocuğu) eklenince, değişince ya da soft delete ile
/// silinince o aggregate'in kayıttan sonraki durumunu olay olarak outbox'a yazar; yakalama uygulama
/// servisi metoduna bağlı değildir.
///
/// <para>
/// Olay, aggregate ile aynı iş biriminin transaction'ında yazılır; gövde, ABP denetim alanlarını
/// uyguladıktan sonra üretilir. Gerekçe: <c>modules/restaurant.sync/SYNC-EVENTS.md</c> "Kutuda yakalama".
/// </para>
/// </summary>
public sealed class SyncEventCaptureInterceptor : SaveChangesInterceptor
{
    private readonly IServiceProvider _services;

    public SyncEventCaptureInterceptor(IServiceProvider services)
    {
        _services = services;
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        CaptureAsync(eventData.Context, CancellationToken.None).GetAwaiter().GetResult();
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        await CaptureAsync(eventData.Context, cancellationToken);
        return result;
    }

    private async Task CaptureAsync(DbContext? context, CancellationToken cancellationToken)
    {
        // Başlangıç paketi, projeksiyon ve aşağı kanal başka bir tarafta oluşmuş durumu yazar; olay
        // olarak geri gönderilirse aynı durum iki tarafta döngüye girer.
        if (context == null || BootstrapImportScope.IsImporting || SyncProjectionScope.IsProjecting ||
            SyncCaptureSuppressionScope.IsSuppressed)
        {
            return;
        }

        // Yalnız yukarı kanalda yeni yola geçmiş tipler yakalanır; eski yoldan giden bir komutun yazdığı
        // stok hareketi bulutta o komutun yeniden çalıştırılmasıyla oluşur.
        var legacyCommand = SyncCommandInterceptor.IsLegacyCommand(_services.GetRequiredService<IUnitOfWorkManager>().Current);
        var eventTypes = _services.GetRequiredService<IOptions<SyncEventOptions>>().Value.EventTypes.Values
            .Where(x => SyncEventTypes.Live.Contains(x.EventType))
            .Where(x => !(legacyCommand && x.EventType == SyncEventTypes.StockTransaction))
            .ToDictionary(x => x.ClrType, x => x);
        if (eventTypes.Count == 0)
        {
            return;
        }

        var roots = CollectRoots(context, eventTypes);

        if (roots.Count == 0)
        {
            return;
        }

        var organizationUnitId = _services.GetRequiredService<ICurrentOrganizationUnit>().Id;
        if (!organizationUnitId.HasValue)
        {
            throw new BusinessException(SyncErrorCodes.EventContextMissing);
        }

        var tenantId = _services.GetRequiredService<ICurrentTenant>().Id;
        var occurredAt = BranchCommandExecutionContext.Current?.OccurredAt ??
                         ReplayContext.GetOperationTime(_services.GetRequiredService<IClock>());
        var actorUserId = _services.GetRequiredService<ICurrentUser>().Id;
        var terminalId = _services.GetRequiredService<ICurrentTerminal>().Id;
        var causationId = BranchCommandExecutionContext.Current?.CommandId;
        var guids = _services.GetRequiredService<IGuidGenerator>();
        var branchSequence = _services.GetRequiredService<ISyncCommandSequenceGenerator>();

        // Olay senkron modülünün bağlamına eklenir ve iş biriminin kaydıyla yazılır.
        var set = await _services.GetRequiredService<IRepository<SyncEventOutbox, Guid>>().GetDbSetAsync();

        foreach (var (entry, registration) in roots)
        {
            var aggregateId = entry.Metadata.FindPrimaryKey()!.Properties
                .Select(p => entry.Property(p.Name).CurrentValue)
                .Single();
            var streamId = $"{registration.EventType}/{aggregateId}";
            var seq = await NextStreamSeqAsync(set, tenantId, organizationUnitId.Value, streamId, cancellationToken);
            var branchSeq = await branchSequence.NextAsync(tenantId, organizationUnitId.Value, cancellationToken);
            var body = BootstrapRowSerializer.ToRow(entry, temporaryValuesAsDefault: true);

            set.Add(new SyncEventOutbox(
                guids.Create(),
                tenantId,
                organizationUnitId.Value,
                streamId,
                seq,
                branchSeq,
                registration.EventType,
                registration.CurrentVersion,
                occurredAt,
                actorUserId,
                terminalId,
                causationId,
                body,
                SyncEventTypes.WaitsForBranch(entry.Entity)));
        }
    }

    /// <summary>
    /// Değişen girişleri yukarı akan köklerine indirger; her kök bir kez döner. Owned çocuk sahibine
    /// çıkılarak bulunur. Kalıcı silinen kök olay üretmez.
    /// </summary>
    private static List<(EntityEntry Entry, SyncEventRegistration Registration)> CollectRoots(
        DbContext context,
        IReadOnlyDictionary<Type, SyncEventRegistration> eventTypes)
    {
        var roots = new List<(EntityEntry, SyncEventRegistration)>();
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);

        foreach (var entry in context.ChangeTracker.Entries().ToList())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted) ||
                entry.Entity is SyncEventOutbox)
            {
                continue;
            }

            var root = FindRoot(entry);
            if (root == null ||
                root.State is EntityState.Deleted or EntityState.Detached ||
                !eventTypes.TryGetValue(root.Metadata.ClrType, out var registration) ||
                !seen.Add(root.Entity))
            {
                continue;
            }

            roots.Add((root, registration));
        }

        return roots;
    }

    private static EntityEntry? FindRoot(EntityEntry entry)
    {
        while (entry.Metadata.IsOwned())
        {
            var ownership = entry.Metadata.FindOwnership()!;
            var principalValues = ownership.Properties.Select(p => entry.Property(p.Name).CurrentValue).ToArray();
            var principal = entry.Context.ChangeTracker.Entries().FirstOrDefault(candidate =>
                candidate.Metadata == ownership.PrincipalEntityType &&
                ownership.PrincipalKey.Properties
                    .Select((p, index) => Equals(candidate.Property(p.Name).CurrentValue, principalValues[index]))
                    .All(x => x));

            if (principal == null)
            {
                return null;
            }

            entry = principal;
        }

        return entry;
    }

    /// <summary>
    /// Akışın sıradaki numarası: veritabanındaki ve henüz kaydedilmemiş olayların en büyüğü + 1. Aynı
    /// aggregate'e iki işlemin aynı anda yazması aggregate'in eşzamanlılık damgasına takılır; yine de
    /// aynı numara iki kez yazılırsa tekil indeks ikincisini reddeder.
    /// </summary>
    private static async Task<long> NextStreamSeqAsync(
        DbSet<SyncEventOutbox> set,
        Guid? tenantId,
        Guid organizationUnitId,
        string streamId,
        CancellationToken cancellationToken)
    {
        var stored = await set
            .Where(x => x.TenantId == tenantId && x.OrganizationUnitId == organizationUnitId && x.StreamId == streamId)
            .MaxAsync(x => (long?)x.StreamSeq, cancellationToken) ?? 0;
        var pending = set.Local
            .Where(x => x.TenantId == tenantId && x.OrganizationUnitId == organizationUnitId && x.StreamId == streamId)
            .Select(x => x.StreamSeq)
            .DefaultIfEmpty(0)
            .Max();

        return Math.Max(stored, pending) + 1;
    }
}
