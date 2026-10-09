using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Restaurant.Order.Repositories;
using Restaurant.Order.Services;
using Restaurant.Shared.Authority;
using Restaurant.Shared.Data;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Sync;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Replay;
using Restaurant.Sync.BranchCommands;
using Restaurant.Sync.Services;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Application.Services;

[AllowAnonymous]
[DisableAuditing]
public class SyncCommandAppService : AppService, ISyncCommandAppService
{
    private readonly IServiceProvider _services;
    private readonly IUnitOfWorkManager _uows;
    private readonly SyncReplayRegistry _registry;
    private readonly ICurrentOrganizationUnit _branch;

    public SyncCommandAppService(IServiceProvider services, IUnitOfWorkManager uows,
        SyncReplayRegistry registry, ICurrentOrganizationUnit branch)
    {
        _services = services;
        _uows = uows;
        _registry = registry;
        _branch = branch;
    }

    [UnitOfWork(IsDisabled = true)]
    public virtual async Task<SubmitSyncCommandResultDto> SubmitAsync(SubmitSyncCommandDto input)
    {
        if (!_services.GetRequiredService<IConfiguration>().GetValue<bool>("Sync:Replay:Enabled"))
            return Reject(SyncErrorCodes.ReplayDisabled, permanent: false);
        if (input.CommandId == Guid.Empty || input.BoxId == Guid.Empty || input.OrganizationUnitId == Guid.Empty ||
            input.AggregateId == Guid.Empty || input.Seq < 1 || string.IsNullOrWhiteSpace(input.AggregateType) ||
            string.IsNullOrWhiteSpace(input.CommandName) ||
            string.IsNullOrWhiteSpace(input.Credential) || string.IsNullOrWhiteSpace(input.PayloadJson) ||
            input.PayloadJson.Length > 1000000 || input.PayloadHash?.Length != 64 ||
            input.OccurredAt == default || input.OccurredAt > Clock.Now.AddMinutes(5))
            return Reject(SyncErrorCodes.ReplayInvalidPayload);

        BranchBox? box;
        using (var authentication = _uows.Begin(requiresNew: true, isTransactional: false))
        using (_services.GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>())
        using (_services.GetRequiredService<IDataFilter>().Disable<IMultiTenant>())
        {
            // Kiracı ve şube çağrı gövdesinden değil, sabit zamanlı sır doğrulanan kutu kaydından gelir.
            box = await _services.GetRequiredService<IRepository<BranchBox, Guid>>().FindAsync(input.BoxId);
            if (box == null || box.Status == BranchBoxStatus.Revoked || box.TenantId != input.TenantId ||
                box.OrganizationUnitId != input.OrganizationUnitId ||
                !await _services.GetRequiredService<BranchBoxManager>().ValidateCredentialAsync(input.BoxId, input.Credential))
            {
                Logger.LogWarning("Replay kutu/şube doğrulaması reddedildi. BoxId={BoxId}, BranchId={BranchId}", input.BoxId, input.OrganizationUnitId);
                return Reject(SyncErrorCodes.ReplayRejected);
            }
            await authentication.CompleteAsync();
        }

        var oldBranch = _branch.Id;
        using var tenant = CurrentTenant.Change(box.TenantId);
        _branch.Change(box.OrganizationUnitId);
        try
        {
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input.PayloadJson)));
            if (!string.Equals(hash, input.PayloadHash, StringComparison.OrdinalIgnoreCase))
                return Reject(SyncErrorCodes.ReplayInvalidPayload);
            // Credential yenilemesi aynı komutun kimliğini değiştirmez; diğer bütün zarf alanları sabittir.
            // Causation alanı olmayan eski kutuların zarf hash'i rollout sırasında değişmemeli.
            var envelopeBytes = input.CausationCommandId.HasValue
                ? JsonSerializer.SerializeToUtf8Bytes(new
                {
                    input.CommandId, input.BoxId, input.TenantId, input.OrganizationUnitId, input.Seq,
                    input.AggregateId, input.AggregateType, input.CommandName, input.PayloadVersion,
                    input.OccurredAt, input.CatalogVersion, input.ActorUserId, input.TerminalId,
                    input.CausationCommandId, Hash = hash
                })
                : JsonSerializer.SerializeToUtf8Bytes(new
                {
                    input.CommandId, input.BoxId, input.TenantId, input.OrganizationUnitId, input.Seq,
                    input.AggregateId, input.AggregateType, input.CommandName, input.PayloadVersion,
                    input.OccurredAt, input.CatalogVersion, input.ActorUserId, input.TerminalId, Hash = hash
                });
            var envelopeHash = Convert.ToHexString(SHA256.HashData(envelopeBytes));
            try { return await ApplyAsync(input, envelopeHash); }
            catch (BusinessException ex)
            {
                Logger.LogWarning("Replay komutu iş kuralıyla reddedildi. CommandId={CommandId}, Code={Code}, Field={Field}",
                    input.CommandId, ex.Code, ex.Data["Field"]);
                return await RecordFailureAsync(input, envelopeHash, ex.Code ?? SyncErrorCodes.ReplayInvalidPayload);
            }
            catch (Volo.Abp.Authorization.AbpAuthorizationException)
            {
                return await RecordFailureAsync(input, envelopeHash, SyncErrorCodes.ReplayRejected);
            }
            catch (JsonException)
            {
                return await RecordFailureAsync(input, envelopeHash, SyncErrorCodes.ReplayInvalidPayload);
            }
            catch (DbUpdateException)
            {
                // Eşzamanlı aynı teslimde benzersiz indeks kazanır; kaybeden sonucu yeniden okur.
                var concurrent = await ReadExistingAsync(input, envelopeHash);
                if (concurrent != null) return concurrent;
                return await RecordFailureAsync(input, envelopeHash, SyncErrorCodes.ReplayExecutionFailed);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Replay komutu uygulanamadı. CommandId={CommandId}", input.CommandId);
                return await RecordFailureAsync(input, envelopeHash, SyncErrorCodes.ReplayExecutionFailed);
            }
        }
        finally { _branch.Change(oldBranch); }
    }

    private async Task<SubmitSyncCommandResultDto> ApplyAsync(SubmitSyncCommandDto input, string hash)
    {
        using var uow = _uows.Begin(new AbpUnitOfWorkOptions { IsTransactional = true, IsolationLevel = IsolationLevel.Serializable }, requiresNew: true);
        var repository = _services.GetRequiredService<IRepository<SyncCommandInbox, Guid>>();
        var existing = await FindInboxAsync(repository, input);
        if (existing != null && (existing.EnvelopeHash != hash || existing.Applied)) return ToResult(existing, hash);
        var payload = JsonSerializer.Deserialize<SyncInvocationPayload>(input.PayloadJson, SyncReplayRegistry.JsonOptions)
            ?? throw new BusinessException(SyncErrorCodes.ReplayInvalidPayload);
        if (!IsValidPayload(payload)) throw new BusinessException(SyncErrorCodes.ReplayInvalidPayload);
        var last = await LastAsync(repository, input);
        if (existing != null)
        {
            // Daha önce reddedilmiş komutun yeniden denemesi. Kutu kalıcı reddi dead-letter'a alır ve
            // komutu ancak yeniden kuyruğa alınınca gönderir; ret yan etki bırakmadığı (rollback)
            // için aynı satır üzerinde tekrar yürütmek güvenlidir. Satır silinmez: şube sırasını tutar.
            if (last?.Id != existing.Id) return Reject(SyncErrorCodes.ReplayBlocked);
        }
        else
        {
            if (last != null && !last.Applied) return Reject(SyncErrorCodes.ReplayBlocked);
            if (payload.PreviousCommittedSeq != (last?.Seq ?? 0) || input.Seq <= payload.PreviousCommittedSeq)
                return Reject(SyncErrorCodes.ReplaySequenceMismatch, permanent: false);
        }
        _registry.Resolve(input);

        var inbox = existing ?? NewInbox(input, hash);
        // Benzersiz indeks kilidi domain yan etkilerinden ÖNCE alınır; yarışan işlem rollback olur.
        if (existing == null) await repository.InsertAsync(inbox, autoSave: true);
        var principal = await AuthenticateActorAsync(input);
        using var actor = _services.GetRequiredService<ICurrentPrincipalAccessor>().Change(principal);
        using var terminal = _services.GetRequiredService<ICurrentTerminal>().Change(input.TerminalId, null);
        using var authority = _services.GetRequiredService<IWriteAuthorityContext>().Change(
            WriteAuthority.Branch(input.OrganizationUnitId, payload.ExpectedOwnershipVersion));
        var previous = await (await repository.GetQueryableAsync())
            .Where(x => x.TenantId == input.TenantId && x.OrganizationUnitId == input.OrganizationUnitId &&
                x.AggregateId == input.AggregateId && x.Applied).OrderByDescending(x => x.Seq).FirstOrDefaultAsync();
        var map = previous?.LineIdMapJson == null ? new Dictionary<int, int>() :
            JsonSerializer.Deserialize<Dictionary<int, int>>(previous.LineIdMapJson)!;
        using var replay = _services.GetRequiredService<IReplayContext>().Change(
            new ReplayOperation(input.CommandId, input.AggregateId, input.OccurredAt, payload.SourceResult, payload.Attachments, map));
        if (input.AggregateType == "Order")
            await _services.GetRequiredService<ReplayCatalogGuard>().EnsureCompatibleAsync(input.OccurredAt);
        var result = await _registry.ExecuteAsync(_services, input, payload, map);
        map = SyncReplayRegistry.ValidateResult(payload.SourceResult, result, map);
        await ReleaseOwnershipAsync(input, payload.ExpectedOwnershipVersion);
        inbox.Complete(result.GetRawText(), JsonSerializer.Serialize(map), Clock.Now);
        await repository.UpdateAsync(inbox, autoSave: true);
        if (existing != null)
        {
            var exceptions = _services.GetRequiredService<IRepository<Entities.SyncException, Guid>>();
            var exception = await exceptions.FindAsync(x => x.InboxId == inbox.Id);
            if (exception != null)
            {
                exception.MarkResolved(Clock.Now);
                await exceptions.UpdateAsync(exception, autoSave: true);
            }
        }
        if (input.CausationCommandId.HasValue)
        {
            var branchCommands = _services.GetRequiredService<IRepository<BranchCommand, Guid>>();
            var branchCommand = await branchCommands.GetAsync(input.CausationCommandId.Value);
            if (branchCommand.BoxId != input.BoxId ||
                branchCommand.OrganizationUnitId != input.OrganizationUnitId)
                throw new BusinessException(SyncErrorCodes.BranchCommandScopeMismatch);
            branchCommand.ApplyOutcome(BranchCommandOutcome.Completed, Clock.Now,
                errorCode: null, errorSummary: null, nextAttemptAt: null, replayCommandId: input.CommandId);
            await branchCommands.UpdateAsync(branchCommand, autoSave: false);
        }
        await uow.CompleteAsync();
        return new SubmitSyncCommandResultDto { Accepted = true };
    }

    private async Task<ClaimsPrincipal> AuthenticateActorAsync(SubmitSyncCommandDto input)
    {
        var users = await _services.GetRequiredService<IRepository<IdentityUser, Guid>>().GetQueryableAsync();
        var user = await users.Include(x => x.Roles).Include(x => x.OrganizationUnits)
            .SingleOrDefaultAsync(x => x.Id == input.ActorUserId);
        if (user == null || !user.IsActive || user.TenantId != input.TenantId)
            throw new BusinessException(SyncErrorCodes.ReplayRejected);
        var ous = await _services.GetRequiredService<IRepository<OrganizationUnit, Guid>>().GetQueryableAsync();
        var branch = await ous.SingleAsync(x => x.Id == input.OrganizationUnitId);
        var allowed = await ous.Where(x => x.Id == branch.Id || branch.Code.StartsWith(x.Code + "."))
            .Select(x => x.Id).ToListAsync();
        if (!user.OrganizationUnits.Any(x => allowed.Contains(x.OrganizationUnitId)))
            throw new BusinessException(SyncErrorCodes.ReplayRejected);
        if (input.TerminalId.HasValue)
        {
            var terminal = await _services.GetRequiredService<IRepository<HardwareTerminal, Guid>>().FindAsync(input.TerminalId.Value);
            if (terminal == null || !terminal.IsEnabled || terminal.BranchBoxId != input.BoxId ||
                terminal.OrganizationUnitId != input.OrganizationUnitId)
                throw new BusinessException(SyncErrorCodes.ReplayRejected);
        }
        var claims = new List<Claim> { new(AbpClaimTypes.UserId, user.Id.ToString()), new(AbpClaimTypes.UserName, user.UserName) };
        if (user.TenantId.HasValue) claims.Add(new Claim(AbpClaimTypes.TenantId, user.TenantId.Value.ToString()));
        var roleIds = user.Roles.Select(x => x.RoleId).ToList();
        var roles = await _services.GetRequiredService<IRepository<IdentityRole, Guid>>().GetListAsync(x => roleIds.Contains(x.Id));
        claims.AddRange(roles.Select(x => new Claim(AbpClaimTypes.Role, x.Name)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "BranchBoxReplay", AbpClaimTypes.UserName, AbpClaimTypes.Role));
    }

    private async Task ReleaseOwnershipAsync(SubmitSyncCommandDto input, long version)
    {
        if (input.CommandName is "CloseOrder" or "CancelOrder")
        {
            var orders = _services.GetRequiredService<IOrderRepository>();
            var order = await orders.GetAsync(input.AggregateId);
            await _services.GetRequiredService<OrderOwnershipManager>().ReleaseAfterSuccessfulSyncAsync(order,
                input.OrganizationUnitId, version, input.ActorUserId, input.CommandId.ToString());
            await orders.UpdateAsync(order, autoSave: false);
        }
        else if (input.CommandName == "CloseCashSession")
        {
            var session = await _services.GetRequiredService<IRepository<CashSession, Guid>>().GetAsync(input.AggregateId);
            await _services.GetRequiredService<CashSessionManager>().ReleaseOwnershipAfterSuccessfulSyncAsync(
                session, input.OrganizationUnitId, version, Clock.Now);
        }
        else if (input.CommandName == "CloseBusinessDay")
        {
            var day = await _services.GetRequiredService<IRepository<BusinessDay, Guid>>().GetAsync(input.AggregateId);
            await _services.GetRequiredService<BusinessDayManager>().ReleaseOwnershipAfterSuccessfulSyncAsync(
                day, input.OrganizationUnitId, version, Clock.Now);
        }
    }

    private async Task<SubmitSyncCommandResultDto> RecordFailureAsync(SubmitSyncCommandDto input, string hash, string code)
    {
        SyncInvocationPayload? payload;
        try { payload = JsonSerializer.Deserialize<SyncInvocationPayload>(input.PayloadJson, SyncReplayRegistry.JsonOptions); }
        catch (JsonException) { return Reject(SyncErrorCodes.ReplayInvalidPayload); }
        if (payload == null || !IsValidPayload(payload)) return Reject(SyncErrorCodes.ReplayInvalidPayload);

        using var uow = _uows.Begin(new AbpUnitOfWorkOptions { IsTransactional = true, IsolationLevel = IsolationLevel.Serializable }, requiresNew: true);
        var repository = _services.GetRequiredService<IRepository<SyncCommandInbox, Guid>>();
        var existing = await FindInboxAsync(repository, input);
        if (existing != null)
        {
            if (existing.EnvelopeHash != hash || existing.Applied) return ToResult(existing, hash);
            // Yeniden deneme de reddedildi: satır ve istisna kaydı güncellenir, yenisi açılmaz.
            existing.Fail(code, Clock.Now);
            await repository.UpdateAsync(existing, autoSave: true);
            var exceptions = _services.GetRequiredService<IRepository<Entities.SyncException, Guid>>();
            var exception = await exceptions.FindAsync(x => x.InboxId == existing.Id);
            if (exception != null)
            {
                exception.RecordAttempt(Clock.Now);
                await exceptions.UpdateAsync(exception, autoSave: true);
            }
            else
            {
                await exceptions.InsertAsync(new Entities.SyncException(GuidGenerator.Create(), existing), autoSave: true);
            }
            await uow.CompleteAsync();
            return Reject(code);
        }
        var last = await LastAsync(repository, input);
        if (last != null && !last.Applied) return Reject(SyncErrorCodes.ReplayBlocked);
        // Rollback ile hata kaydı arasındaki yarışta daha yeni başarılı komutu geriye alamayız.
        if (payload.PreviousCommittedSeq != (last?.Seq ?? 0) || input.Seq <= payload.PreviousCommittedSeq)
            return Reject(SyncErrorCodes.ReplaySequenceMismatch, permanent: false);
        var inbox = NewInbox(input, hash);
        inbox.Fail(code, Clock.Now);
        await repository.InsertAsync(inbox, autoSave: true);
        await _services.GetRequiredService<IRepository<Entities.SyncException, Guid>>()
            .InsertAsync(new Entities.SyncException(GuidGenerator.Create(), inbox), autoSave: true);
        await uow.CompleteAsync();
        return Reject(code);
    }

    private async Task<SyncCommandInbox?> FindInboxAsync(IRepository<SyncCommandInbox, Guid> repository,
        SubmitSyncCommandDto input)
    {
        // CommandId tenant genelinde benzersizdir. Şube filtresi açık bırakılırsa başka şubedeki
        // aynı kimlik görünmez, unique index yarışı da anlamlı ReplayConflict yerine 500 üretir.
        using var unfiltered = _services.GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>();
        return await repository.FindAsync(x => x.TenantId == input.TenantId &&
            ((x.OrganizationUnitId == input.OrganizationUnitId && x.Seq == input.Seq) ||
             x.CommandId == input.CommandId));
    }

    private static SubmitSyncCommandResultDto ToResult(SyncCommandInbox existing, string hash)
    {
        if (existing.EnvelopeHash != hash) return Reject(SyncErrorCodes.ReplayConflict);
        return existing.Applied ? new SubmitSyncCommandResultDto { Accepted = true, IsDuplicate = true } :
            Reject(existing.ErrorCode ?? SyncErrorCodes.ReplayBlocked);
    }

    private async Task<SubmitSyncCommandResultDto?> ReadExistingAsync(SubmitSyncCommandDto input, string hash)
    {
        using var uow = _uows.Begin(requiresNew: true, isTransactional: false);
        var existing = await FindInboxAsync(_services.GetRequiredService<IRepository<SyncCommandInbox, Guid>>(), input);
        await uow.CompleteAsync();
        // Sonucu ve hatası olmayan aynı teslim, eşzamanlı bir sonucun değil bu denemenin yarım
        // kalmış yazımıdır; hata kaydı yoluna gider.
        if (existing == null || (existing.EnvelopeHash == hash && !existing.Applied && existing.ErrorCode == null))
            return null;
        return ToResult(existing, hash);
    }

    private static async Task<SyncCommandInbox?> LastAsync(IRepository<SyncCommandInbox, Guid> repository, SubmitSyncCommandDto input)
        => await (await repository.GetQueryableAsync()).Where(x => x.TenantId == input.TenantId &&
            x.OrganizationUnitId == input.OrganizationUnitId).OrderByDescending(x => x.Seq).FirstOrDefaultAsync();

    private SyncCommandInbox NewInbox(SubmitSyncCommandDto input, string hash) => new(GuidGenerator.Create(),
        input.TenantId, input.OrganizationUnitId, input.BoxId, input.CommandId, input.AggregateId,
        input.Seq, hash, input.PayloadJson, Clock.Now, JsonSerializer.Serialize(new
        {
            input.CommandName, input.AggregateType, input.PayloadVersion, input.OccurredAt,
            input.CatalogVersion, input.ActorUserId, input.TerminalId, input.CausationCommandId
        }));

    /// <summary>
    /// Bulutun kendi hatası ve tanımadığı komut geçicidir: kuyruk şube genelinde sıralı olduğu için
    /// kalıcı ret, sebep kalksa bile şubenin bütün senkronunu insan müdahalesine kadar durdurur.
    /// </summary>
    private static readonly HashSet<string> TransientErrors =
        [SyncErrorCodes.ReplayExecutionFailed, SyncErrorCodes.ReplayUnsupportedCommand];

    private static SubmitSyncCommandResultDto Reject(string error)
        => Reject(error, permanent: !TransientErrors.Contains(error));

    private static SubmitSyncCommandResultDto Reject(string error, bool permanent)
        => new() { Error = error, IsPermanentFailure = permanent };

    private static bool IsValidPayload(SyncInvocationPayload payload)
        => payload.Arguments != null && payload.SourceResult.ValueKind is JsonValueKind.Object or JsonValueKind.Array &&
           payload.PreviousCommittedSeq >= 0 && payload.ExpectedOwnershipVersion >= 0;
}
