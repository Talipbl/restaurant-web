using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Restaurant.Inventory.Permissions;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.BranchCommands;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Protocol;
using Restaurant.Sync.Services;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Settings;
using Volo.Abp.Uow;

namespace Restaurant.Sync.Application.Services;

public class BranchCommandAppService : AppService, IBranchCommandAppService
{
    private static readonly IReadOnlyDictionary<string, string> CommandPolicies =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [InventoryBranchCommandNames.CreateGoodsReceipt] = ProcurementPermissions.GoodsReceipts.Create,
            [InventoryBranchCommandNames.CreateStockCount] = InventoryPermissions.StockCounts.Create,
            [InventoryBranchCommandNames.StartStockCount] = InventoryPermissions.StockCounts.Start,
            [InventoryBranchCommandNames.SetStockCountLine] = InventoryPermissions.StockCounts.Update,
            [InventoryBranchCommandNames.ApproveStockCount] = InventoryPermissions.StockCounts.Approve,
            [InventoryBranchCommandNames.CancelStockCount] = InventoryPermissions.StockCounts.Cancel,
            [InventoryBranchCommandNames.CreateProductionOrder] = InventoryPermissions.ProductionOrders.Create,
            [InventoryBranchCommandNames.CreateStockTransaction] = InventoryPermissions.StockTransactions.Create,
            [InventoryBranchCommandNames.CreateSupplierReturn] = ProcurementPermissions.SupplierReturns.Create,
            [InventoryBranchCommandNames.CreateStockTransfer] = InventoryPermissions.StockTransfers.Create,
            [InventoryBranchCommandNames.SendStockTransfer] = InventoryPermissions.StockTransfers.Send,
            [InventoryBranchCommandNames.ReceiveStockTransfer] = InventoryPermissions.StockTransfers.Receive,
            [InventoryBranchCommandNames.CancelStockTransfer] = InventoryPermissions.StockTransfers.Cancel,
            [InventoryBranchCommandNames.ClosePurchaseOrder] = ProcurementPermissions.PurchaseOrders.Close,
            [InventoryBranchCommandNames.CancelPurchaseOrder] = ProcurementPermissions.PurchaseOrders.Cancel
        };

    private readonly IRepository<BranchCommand, Guid> _commands;
    private readonly IRepository<BranchBox, Guid> _boxes;
    private readonly BranchBoxManager _boxManager;
    private readonly IOrganizationUnitScopeProvider _ouScope;
    private readonly IDataFilter _dataFilter;
    private readonly IUnitOfWorkManager _uows;
    private readonly IOptions<SyncProtocolOptions> _protocolOptions;

    private SyncProtocolRange ProtocolRange =>
        _protocolOptions.Value.Get(SyncProtocolChannel.BranchCommand);

    public BranchCommandAppService(
        IRepository<BranchCommand, Guid> commands,
        IRepository<BranchBox, Guid> boxes,
        BranchBoxManager boxManager,
        IOrganizationUnitScopeProvider ouScope,
        IDataFilter dataFilter,
        IUnitOfWorkManager uows,
        IOptions<SyncProtocolOptions> protocolOptions)
    {
        _protocolOptions = protocolOptions;
        _commands = commands;
        _boxes = boxes;
        _boxManager = boxManager;
        _ouScope = ouScope;
        _dataFilter = dataFilter;
        _uows = uows;
    }

    [Authorize]
    public async Task<BranchCommandDto> EnqueueAsync(EnqueueBranchCommandDto input)
    {
        if (!await SettingProvider.IsTrueAsync(SyncSettings.InventoryCommandRoutingEnabled))
            throw new BusinessException(SyncErrorCodes.BranchCommandRoutingDisabled);

        if (!CommandPolicies.TryGetValue(input.CommandName, out var policy))
            throw new BusinessException(SyncErrorCodes.BranchCommandUnsupported)
                .WithData("CommandName", input.CommandName);

        if (!await AuthorizationService.IsGrantedAsync(policy))
            throw new AbpAuthorizationException();
        if (!await _ouScope.IsAccessibleAsync(input.OrganizationUnitId))
            throw new AbpAuthorizationException();
        if (input.PayloadJson.Length > BranchCommandConsts.MaxPayloadLength)
            throw new BusinessException(SyncErrorCodes.BranchCommandInvalidPayload);

        var now = Clock.Now;
        if (input.ExpiresAt.HasValue && input.ExpiresAt <= now)
            throw new BusinessException(SyncErrorCodes.BranchCommandNotDeliverable);

        using var uow = _uows.Begin(
            new AbpUnitOfWorkOptions { IsTransactional = true, IsolationLevel = IsolationLevel.Serializable },
            requiresNew: true);

        BranchBox box;
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            box = await (await _boxes.GetQueryableAsync())
                .SingleOrDefaultAsync(x => x.OrganizationUnitId == input.OrganizationUnitId &&
                                           x.Status == BranchBoxStatus.Active)
                ?? throw new BusinessException(SyncErrorCodes.BranchCommandTargetUnavailable)
                    .WithData("OrganizationUnitId", input.OrganizationUnitId);
        }

        var payloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input.PayloadJson)));
        var duplicate = await _commands.FindAsync(x =>
            x.TenantId == CurrentTenant.Id && x.BoxId == box.Id && x.IdempotencyKey == input.IdempotencyKey);
        if (duplicate != null)
        {
            if (duplicate.CommandName != input.CommandName || duplicate.PayloadHash != payloadHash ||
                duplicate.OrganizationUnitId != input.OrganizationUnitId)
                throw new BusinessException(SyncErrorCodes.BranchCommandEnvelopeConflict);
            await uow.CompleteAsync();
            return Map(duplicate);
        }

        var query = await _commands.GetQueryableAsync();
        var sequence = (await query.Where(x => x.TenantId == CurrentTenant.Id && x.BoxId == box.Id)
            .MaxAsync(x => (long?)x.Sequence) ?? 0) + 1;
        var command = new BranchCommand(
            GuidGenerator.Create(), input.OrganizationUnitId, box.Id, sequence,
            input.CommandName, BranchCommandConsts.ProtocolVersion, input.PayloadJson, payloadHash,
            input.IdempotencyKey, input.CorrelationId ?? GuidGenerator.Create(), CurrentUser.Id,
            input.AggregateId, input.ExpectedVersion, now, input.ExpiresAt)
        {
            TenantId = CurrentTenant.Id
        };
        await _commands.InsertAsync(command, autoSave: true);
        await uow.CompleteAsync();
        return Map(command);
    }

    [Authorize]
    public async Task<BranchCommandDto> GetAsync(Guid id)
    {
        var command = await _commands.GetAsync(id);
        if (!await _ouScope.IsAccessibleAsync(command.OrganizationUnitId))
            throw new AbpAuthorizationException();
        return Map(command);
    }

    [Authorize]
    public async Task<BranchCommandDto> CancelAsync(Guid id)
    {
        var command = await _commands.GetAsync(id);
        if (!await _ouScope.IsAccessibleAsync(command.OrganizationUnitId))
            throw new AbpAuthorizationException();
        command.Cancel(Clock.Now);
        await _commands.UpdateAsync(command, autoSave: true);
        return Map(command);
    }

    [AllowAnonymous]
    public async Task<BranchCommandEnvelopeDto> PullAsync(PullBranchCommandDto input)
    {
        if (!ProtocolRange.Accepts(input.ProtocolVersion))
            return RejectedEnvelope(ProtocolRange.Current);

        var box = await AuthenticateBoxAsync(input.BoxId, input.Credential);
        if (box == null)
            return RejectedEnvelope(input.ProtocolVersion);
        if (box.Status == BranchBoxStatus.Revoked)
            return RejectedEnvelope(input.ProtocolVersion, isRevoked: true);

        using (CurrentTenant.Change(box.TenantId))
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            if (!await SettingProvider.IsTrueAsync(SyncSettings.InventoryCommandRoutingEnabled))
                return new BranchCommandEnvelopeDto { Accepted = true, ProtocolVersion = input.ProtocolVersion };

            var now = Clock.Now;
            var query = await _commands.GetQueryableAsync();
            var candidates = await query
                .Where(x => x.BoxId == box.Id &&
                    (x.Status == BranchCommandStatus.Queued ||
                     x.Status == BranchCommandStatus.Delivered ||
                     x.Status == BranchCommandStatus.RetryScheduled))
                .OrderBy(x => x.Sequence)
                .Take(25)
                .ToListAsync();

            foreach (var expired in candidates.Where(x => x.ExpiresAt.HasValue && x.ExpiresAt <= now))
            {
                expired.Expire(now);
                await _commands.UpdateAsync(expired, autoSave: false);
            }

            var command = candidates.FirstOrDefault(x => x.IsDeliverable(now));
            if (command == null)
                return new BranchCommandEnvelopeDto { Accepted = true, ProtocolVersion = input.ProtocolVersion };

            command.MarkDelivered(now);
            await _commands.UpdateAsync(command, autoSave: true);
            return Envelope(command, input.ProtocolVersion);
        }
    }

    [AllowAnonymous]
    public async Task ReportOutcomeAsync(ReportBranchCommandOutcomeDto input)
    {
        if (input.Outcome is BranchCommandOutcome.Completed or BranchCommandOutcome.Executing)
            throw new BusinessException(SyncErrorCodes.BranchCommandInvalidPayload);

        var box = await AuthenticateBoxAsync(input.BoxId, input.Credential)
            ?? throw new BusinessException(SyncErrorCodes.BranchCommandScopeMismatch);
        using (CurrentTenant.Change(box.TenantId))
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        {
            var command = await _commands.GetAsync(input.CommandId);
            if (command.BoxId != box.Id || command.OrganizationUnitId != box.OrganizationUnitId)
                throw new BusinessException(SyncErrorCodes.BranchCommandScopeMismatch);
            command.ApplyOutcome(input.Outcome, Clock.Now, input.ErrorCode,
                input.ErrorSummary, input.NextAttemptAt, input.ReplayCommandId);
            await _commands.UpdateAsync(command, autoSave: true);
        }
    }

    private async Task<BranchBox?> AuthenticateBoxAsync(Guid boxId, string credential)
    {
        using (_dataFilter.Disable<IMultiOrganizationUnit>())
        using (_dataFilter.Disable<IMultiTenant>())
        {
            var box = await _boxes.FindAsync(boxId);
            if (box == null || box.Status == BranchBoxStatus.Revoked)
                return box;
            return await _boxManager.ValidateCredentialAsync(boxId, credential) ? box : null;
        }
    }

    // Aralık dışı retde bulutun sürümü döner: kutu bunu kendi sürümüyle karşılaştırıp "kutu güncellenmeli"
    // ile "bulut eski" durumlarını ayırır. Diğer retlerde kutunun kendi sürümü döner; kutu bunu sürüm
    // uyuşmazlığı saymaz.
    private BranchCommandEnvelopeDto RejectedEnvelope(int protocolVersion, bool isRevoked = false) => new()
    {
        Accepted = false,
        IsRevoked = isRevoked,
        ProtocolVersion = protocolVersion
    };

    // Zarf kutunun sürümüyle verilir: kutu zarfın sürümünü kendi sürümüyle eşitlik kontrolünden geçirir.
    private static BranchCommandEnvelopeDto Envelope(BranchCommand command, int boxProtocolVersion) => new()
    {
        Accepted = true,
        ProtocolVersion = boxProtocolVersion,
        CommandId = command.Id,
        TenantId = command.TenantId,
        OrganizationUnitId = command.OrganizationUnitId,
        BoxId = command.BoxId,
        Sequence = command.Sequence,
        CommandName = command.CommandName,
        PayloadVersion = command.PayloadVersion,
        PayloadJson = command.PayloadJson,
        PayloadHash = command.PayloadHash,
        CorrelationId = command.CorrelationId,
        ActorUserId = command.ActorUserId,
        AggregateId = command.AggregateId,
        ExpectedVersion = command.ExpectedVersion,
        ExpiresAt = command.ExpiresAt
    };

    private static BranchCommandDto Map(BranchCommand command) => new()
    {
        Id = command.Id,
        OrganizationUnitId = command.OrganizationUnitId,
        BoxId = command.BoxId,
        Sequence = command.Sequence,
        CommandName = command.CommandName,
        IdempotencyKey = command.IdempotencyKey,
        CorrelationId = command.CorrelationId,
        AggregateId = command.AggregateId,
        Status = command.Status,
        DeliveryCount = command.DeliveryCount,
        AvailableAt = command.AvailableAt,
        ExpiresAt = command.ExpiresAt,
        LastAttemptAt = command.LastAttemptAt,
        CompletedAt = command.CompletedAt,
        LastErrorCode = command.LastErrorCode,
        LastErrorSummary = command.LastErrorSummary,
        ReplayCommandId = command.ReplayCommandId
    };
}
