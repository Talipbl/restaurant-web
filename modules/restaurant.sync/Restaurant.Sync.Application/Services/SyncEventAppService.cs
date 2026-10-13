using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Services;

/// <summary>
/// Kutudan gelen olayı alır, okur ve yansıtır. Kalıcı ret yalnız üç durumdadır: zarf bozuk, kutu
/// kimliği doğrulanmıyor, bütünlük tutmuyor (ve onların türevi: gövdenin kiracı/şube sınırı, aynı
/// kimlikle farklı olay). İş kuralı açısından tutarsız durum reddedilmez; uygulanır ya da bekletilir
/// ve mutabakat işareti açılır.
///
/// <para>
/// Kabul edilmeyen ve kalıcı olmayan her yanıt kutu için "yeniden dene"dir: kutu aynı akışın sonraki
/// olayını göndermez, böylece bekletilen akış bulutta da bekler; diğer akışlar etkilenmez.
/// </para>
/// </summary>
[AllowAnonymous]
[DisableAuditing]
public class SyncEventAppService : AppService, ISyncEventAppService
{
    private readonly IServiceProvider _services;
    private readonly IUnitOfWorkManager _uows;
    private readonly ICurrentOrganizationUnit _branch;
    private readonly SyncEventReader _reader;
    private readonly SyncEventProjector _projector;

    public SyncEventAppService(
        IServiceProvider services,
        IUnitOfWorkManager uows,
        ICurrentOrganizationUnit branch,
        SyncEventReader reader,
        SyncEventProjector projector)
    {
        _services = services;
        _uows = uows;
        _branch = branch;
        _reader = reader;
        _projector = projector;
    }

    [UnitOfWork(IsDisabled = true)]
    public virtual async Task<SubmitSyncEventResultDto> SubmitAsync(SubmitSyncEventDto input)
    {
        var @event = ToEvent(input);
        if (@event == null || @event.Envelope.FindEmptyFields().Count > 0)
        {
            return Permanent(SyncErrorCodes.EventEnvelopeInvalid);
        }

        var envelope = @event.Envelope;
        var box = string.IsNullOrWhiteSpace(input.Credential)
            ? null
            : await _services.GetRequiredService<BranchBoxRequestAuthenticator>().AuthenticateAsync(
                envelope.BoxId!.Value, envelope.TenantId, envelope.OrganizationUnitId!.Value, input.Credential);
        if (box == null)
        {
            Logger.LogWarning("Olay kutu/şube doğrulaması reddedildi. BoxId={BoxId}, BranchId={BranchId}",
                envelope.BoxId, envelope.OrganizationUnitId);
            return Permanent(SyncErrorCodes.EventBoxRejected);
        }

        var previousBranch = _branch.Id;
        using var tenant = CurrentTenant.Change(box.TenantId);
        _branch.Change(box.OrganizationUnitId);
        try
        {
            return await ApplyAsync(@event, input.Body.GetRawText(), box.Id, box.OrganizationUnitId);
        }
        catch (DbUpdateException exception)
        {
            // Aynı olayın eşzamanlı teslimini tekil indeks yakalar; kaybeden kaydı yeniden okur.
            var concurrent = await ReadExistingAsync(envelope);
            if (concurrent != null)
            {
                return concurrent;
            }

            // Bağlı kayıt (ör. katalog satırı) bulutta henüz yoksa veritabanı yabancı anahtarla reddeder.
            Logger.LogWarning(exception, "Olay yazılamadı. EventId={EventId}", envelope.EventId);
            return Transient(SyncErrorCodes.EventProjectionFailed);
        }
        catch (BusinessException exception) when (exception.Code == SyncErrorCodes.BranchCommandScopeMismatch)
        {
            return Permanent(SyncErrorCodes.BranchCommandScopeMismatch);
        }
        catch (BusinessException exception) when (exception.Code == Restaurant.Inventory.InventoryErrorCodes.BranchStockTransactionScopeMismatch)
        {
            return Permanent(SyncErrorCodes.EventScopeMismatch);
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Olay uygulanamadı. EventId={EventId}", envelope.EventId);
            return Transient(SyncErrorCodes.EventProjectionFailed);
        }
        finally
        {
            _branch.Change(previousBranch);
        }
    }

    private async Task<SubmitSyncEventResultDto> ApplyAsync(SyncEvent @event, string bodyJson, Guid boxId, Guid branchId)
    {
        var envelope = @event.Envelope;
        using var uow = _uows.Begin(requiresNew: true, isTransactional: true);
        using var unscoped = _services.GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>();
        using var withDeleted = _services.GetRequiredService<IDataFilter>().Disable<ISoftDelete>();

        var inboxes = _services.GetRequiredService<IRepository<SyncEventInbox, Guid>>();
        var existing = await inboxes.FindAsync(x => x.TenantId == envelope.TenantId && x.EventId == envelope.EventId);
        if (existing != null)
        {
            if (!string.Equals(existing.PayloadHash, envelope.PayloadHash, StringComparison.OrdinalIgnoreCase))
            {
                return Permanent(SyncErrorCodes.EventConflict);
            }

            if (existing.Status == SyncEventInboxStatus.Applied)
            {
                return new SubmitSyncEventResultDto { Accepted = true, IsDuplicate = true };
            }
        }

        var registration = _reader.FindRegistration(envelope.EventType);
        if (registration == null)
        {
            return Transient(SyncErrorCodes.EventTypeUnknown);
        }

        var dbContext = await BootstrapDbContextResolver.GetDbContextAsync(_services, registration.ClrType);
        var entityType = dbContext.Model.FindEntityType(registration.ClrType)!;

        var decision = _reader.Read(@event, dbContext.Model);
        if (decision.Outcome == SyncEventReadOutcome.PermanentReject)
        {
            return Permanent(decision.ReasonCode!);
        }

        if (decision.Outcome == SyncEventReadOutcome.TransientReject)
        {
            return Transient(decision.ReasonCode!);
        }

        var body = decision.Body ?? @event.Body;
        if (!StreamMatchesBody(envelope, entityType, body))
        {
            return Permanent(SyncErrorCodes.EventEnvelopeInvalid);
        }

        if (BootstrapRowScope.FindMismatch(entityType, body, envelope.TenantId, branchId) != null)
        {
            return Permanent(SyncErrorCodes.EventScopeMismatch);
        }

        var sequence = await CheckSequenceAsync(inboxes, envelope, branchId);
        if (sequence != null)
        {
            return sequence;
        }

        var inbox = existing;
        if (inbox == null)
        {
            // Satır domain yazımından önce eklenir: tekil indeks eşzamanlı aynı teslimi burada durdurur.
            inbox = new SyncEventInbox(GuidGenerator.Create(), envelope.TenantId, branchId, boxId, envelope, bodyJson, Clock.Now);
            await inboxes.InsertAsync(inbox, autoSave: true);
        }
        else
        {
            inbox.RecordAttempt(Clock.Now);
        }

        var aggregateId = AggregateIdOf(envelope);

        if (decision.Outcome == SyncEventReadOutcome.Hold)
        {
            await HoldAsync(inboxes, inbox, aggregateId, SyncExceptionKind.FieldMissing,
                SyncErrorCodes.EventFieldMissing, string.Join(", ", decision.MissingFields));
            await uow.CompleteAsync();
            return Transient(SyncErrorCodes.EventFieldMissing);
        }

        var upstreamTypes = _reader.Registrations.Select(x => x.ClrType).ToHashSet();
        using var projection = Restaurant.Shared.Sync.SyncProjectionScope.Begin();
        var outcome = SyncEventProjector.Project(dbContext, entityType, body, branchId, upstreamTypes);

        switch (outcome.Outcome)
        {
            case SyncEventReadOutcome.Hold:
                await HoldAsync(inboxes, inbox, aggregateId, outcome.ExceptionKind!.Value, outcome.ErrorCode!, outcome.Detail);
                await uow.CompleteAsync();
                return Transient(outcome.ErrorCode!);
            case SyncEventReadOutcome.TransientReject:
                return Transient(outcome.ErrorCode!);
            case SyncEventReadOutcome.PermanentReject:
                return Permanent(outcome.ErrorCode!);
        }

        await _projector.ApplySideEffectsAsync(
            outcome.Entity!, outcome.IsInserted, branchId, boxId, envelope.EventId!.Value, envelope.ActorUserId, envelope.CausationId);
        await uow.SaveChangesAsync();

        inbox.MarkApplied(Clock.Now);
        await inboxes.UpdateAsync(inbox, autoSave: true);
        await ResolveHoldsAsync(inbox);
        await FlagInactiveActorAsync(inbox, aggregateId, envelope.ActorUserId);
        // Bekletme işaretleri çözüldükten sonra: kasa farkı işareti bu olayın uygulanmasıyla açılır, çözülmemeli.
        await _services.GetRequiredService<SyncEventClosingEffects>().ApplyAsync(outcome.Entity!, inbox, envelope.ActorUserId);
        await _services.GetRequiredService<SyncEventInventoryEffects>().ApplyAsync(outcome, inbox, branchId);

        await uow.CompleteAsync();
        return new SubmitSyncEventResultDto { Accepted = true };
    }

    /// <summary>
    /// Akış sırası şube başına tutulur. Uygulanmış bir sıraya farklı bir olay gelirse çakışmadır;
    /// beklenen sıradan büyükse önceki olay gelene kadar bekler.
    /// </summary>
    private static async Task<SubmitSyncEventResultDto?> CheckSequenceAsync(
        IRepository<SyncEventInbox, Guid> inboxes,
        SyncEventEnvelope envelope,
        Guid branchId)
    {
        var query = await inboxes.GetQueryableAsync();
        var stream = query.Where(x => x.TenantId == envelope.TenantId && x.OrganizationUnitId == branchId &&
                                      x.StreamId == envelope.StreamId);

        if (await stream.AnyAsync(x => x.StreamSeq == envelope.StreamSeq && x.EventId != envelope.EventId))
        {
            return Permanent(SyncErrorCodes.EventConflict);
        }

        var lastApplied = await stream
            .Where(x => x.Status == SyncEventInboxStatus.Applied)
            .MaxAsync(x => (long?)x.StreamSeq) ?? 0;

        return envelope.StreamSeq > lastApplied + 1 ? Transient(SyncErrorCodes.EventSequenceGap) : null;
    }

    private async Task HoldAsync(
        IRepository<SyncEventInbox, Guid> inboxes,
        SyncEventInbox inbox,
        Guid aggregateId,
        SyncExceptionKind kind,
        string errorCode,
        string? detail)
    {
        inbox.Wait(errorCode, Clock.Now);
        await inboxes.UpdateAsync(inbox, autoSave: true);

        var exceptions = _services.GetRequiredService<IRepository<SyncException, Guid>>();
        var flag = await exceptions.FindAsync(x => x.EventInboxId == inbox.Id && x.Kind == kind);
        if (flag == null)
        {
            await exceptions.InsertAsync(
                new SyncException(GuidGenerator.Create(), inbox, aggregateId, kind, errorCode, detail, Clock.Now),
                autoSave: true);
        }
        else
        {
            flag.RecordAttempt(Clock.Now);
            await exceptions.UpdateAsync(flag, autoSave: true);
        }
    }

    /// <summary>Bekletme nedeni ortadan kalkıp olay uygulanınca bekletme işaretleri çözülmüş sayılır.</summary>
    private async Task ResolveHoldsAsync(SyncEventInbox inbox)
    {
        var exceptions = _services.GetRequiredService<IRepository<SyncException, Guid>>();
        foreach (var flag in await exceptions.GetListAsync(x => x.EventInboxId == inbox.Id && !x.Resolved))
        {
            flag.MarkResolved(Clock.Now);
            await exceptions.UpdateAsync(flag, autoSave: true);
        }
    }

    /// <summary>
    /// Olayı yapan kullanıcı bulutta pasif ya da yoksa olay yine uygulanır; işlem kutuda fiilen
    /// yapılmıştır. Mutabakat ekranı için işaret açılır.
    /// </summary>
    private async Task FlagInactiveActorAsync(SyncEventInbox inbox, Guid aggregateId, Guid? actorUserId)
    {
        if (!actorUserId.HasValue)
        {
            return;
        }

        var user = await _services.GetRequiredService<IRepository<IdentityUser, Guid>>().FindAsync(actorUserId.Value);
        if (user is { IsActive: true })
        {
            return;
        }

        await _services.GetRequiredService<IRepository<SyncException, Guid>>().InsertAsync(
            new SyncException(GuidGenerator.Create(), inbox, aggregateId, SyncExceptionKind.Actor,
                SyncErrorCodes.EventActorInactive, user == null ? "Kullanıcı bulunamadı" : "Kullanıcı pasif", Clock.Now),
            autoSave: true);
    }

    private async Task<SubmitSyncEventResultDto?> ReadExistingAsync(SyncEventEnvelope envelope)
    {
        using var uow = _uows.Begin(requiresNew: true, isTransactional: false);
        using var unscoped = _services.GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>();
        var existing = await _services.GetRequiredService<IRepository<SyncEventInbox, Guid>>()
            .FindAsync(x => x.TenantId == envelope.TenantId && x.EventId == envelope.EventId);
        await uow.CompleteAsync();

        if (existing == null)
        {
            return null;
        }

        if (!string.Equals(existing.PayloadHash, envelope.PayloadHash, StringComparison.OrdinalIgnoreCase))
        {
            return Permanent(SyncErrorCodes.EventConflict);
        }

        return existing.Status == SyncEventInboxStatus.Applied
            ? new SubmitSyncEventResultDto { Accepted = true, IsDuplicate = true }
            : null;
    }

    /// <summary>
    /// Akış sırası <c>StreamId</c> ile, yansıtma gövdedeki anahtarla yapılır; ikisi aynı aggregate'i
    /// göstermezse sıra garantisi ve mutabakat işareti başka bir aggregate'e bağlanır.
    /// </summary>
    private static bool StreamMatchesBody(SyncEventEnvelope envelope, IEntityType entityType, BootstrapRow body)
    {
        var key = entityType.FindPrimaryKey()!.Properties;
        if (key.Count != 1 || !body.Values.TryGetValue(key[0].Name, out var element))
        {
            return false;
        }

        return string.Equals(envelope.StreamId, $"{envelope.EventType}/{BootstrapRowSerializer.ReadValue(key[0], element)}",
            StringComparison.Ordinal);
    }

    private static Guid AggregateIdOf(SyncEventEnvelope envelope)
    {
        var separator = envelope.StreamId!.IndexOf('/');
        return separator >= 0 && Guid.TryParse(envelope.StreamId[(separator + 1)..], out var id) ? id : Guid.Empty;
    }

    private static SyncEvent? ToEvent(SubmitSyncEventDto input)
    {
        if (input.Body.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        BootstrapRow? body;
        try
        {
            body = input.Body.Deserialize<BootstrapRow>(BootstrapJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }

        return body == null
            ? null
            : new SyncEvent
            {
                Envelope = new SyncEventEnvelope
                {
                    EventId = input.EventId,
                    StreamId = input.StreamId,
                    StreamSeq = input.StreamSeq,
                    EventType = input.EventType,
                    SchemaVersion = input.SchemaVersion,
                    OccurredAt = input.OccurredAt,
                    BoxId = input.BoxId,
                    TenantId = input.TenantId,
                    OrganizationUnitId = input.OrganizationUnitId,
                    ActorUserId = input.ActorUserId,
                    TerminalId = input.TerminalId,
                    CausationId = input.CausationId,
                    PayloadHash = input.PayloadHash
                },
                Body = body
            };
    }

    private static SubmitSyncEventResultDto Transient(string error) => new() { Error = error };

    private static SubmitSyncEventResultDto Permanent(string error) => new() { Error = error, IsPermanentFailure = true };
}
