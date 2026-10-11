using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Services;
using Restaurant.Inventory;
using Restaurant.Inventory.Dtos.GoodsReceiptDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Shared.Authority;
using Restaurant.Shared.Data;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.BranchCommands;
using Restaurant.Sync.Configuration;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Runtime;
using Restaurant.Sync.Services;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;
using Volo.Abp.SettingManagement;
using Volo.Abp.Uow;
using Xunit;

namespace Restaurant.Sync.Tests.Replay;

/// <summary>
/// Gönderilmiş satınalma siparişinin şube tarafı: kutuda mal kabul ve buluttan şube komutu olarak
/// gelen kapatma/iptal, kutudaki outbox kaydından kurulan gerçek zarfla buluta replay edilir.
///
/// <para>
/// Test host'u tek veritabanıdır. Kutu işlemi yapıldıktan sonra bulutun henüz görmediği alanlar
/// (mal kabul belgesi, stok etkileri, sipariş satırlarının teslim miktarı ve durumu) eski hâline
/// döndürülür; replay bunları yeniden üretmek zorundadır.
/// </para>
/// </summary>
public class ReplayPurchaseOrder_Tests : SyncIntegrationTestBase
{
    [Fact]
    public async Task Box_goods_receipt_on_channel_order_should_replay_onto_the_same_lines()
    {
        var branch = await ArrangeBranchAsync();
        var lineIds = branch.LineIds;

        var command = await OnBoxAsync(branch, () => GetRequiredService<IGoodsReceiptAppService>()
            .CreateAsync(Receipt(branch, (lineIds[0], 5m), (lineIds[1], 1m))));
        await ForgetBoxReceiptsAsync(branch);

        var result = await GetRequiredService<ISyncCommandAppService>().SubmitAsync(command);

        result.Error.ShouldBeNull();
        result.Accepted.ShouldBeTrue();
        var order = await ReadOrderAsync(branch.OrderId);
        order.Lines.Single(x => x.Id == lineIds[0]).ReceivedQuantity.ShouldBe(5m);
        order.Lines.Single(x => x.Id == lineIds[1]).ReceivedQuantity.ShouldBe(1m);
        order.Status.ShouldBe(PurchaseOrderStatus.Sent);
    }

    [Fact]
    public async Task Close_command_from_portal_should_run_on_box_and_complete_after_replay()
    {
        var branch = await ArrangeBranchAsync();

        var commandId = await EnqueueAsync(branch, InventoryBranchCommandNames.ClosePurchaseOrder);
        var execution = await ExecuteOnBoxAsync(branch);

        execution.Error.ShouldBeNull();
        (await ReadOrderAsync(branch.OrderId)).Status.ShouldBe(PurchaseOrderStatus.Closed);
        (await ReadCommandAsync(commandId)).Status.ShouldBe(BranchCommandStatus.AwaitingReplay);

        var replay = await ReadOutboxEnvelopeAsync(branch);
        replay.CommandName.ShouldBe("ClosePurchaseOrder");
        replay.CausationCommandId.ShouldBe(commandId);
        await RestoreCloudOrderAsync(branch.OrderId);

        var result = await GetRequiredService<ISyncCommandAppService>().SubmitAsync(replay);

        result.Error.ShouldBeNull();
        result.Accepted.ShouldBeTrue();
        (await ReadOrderAsync(branch.OrderId)).Status.ShouldBe(PurchaseOrderStatus.Closed);
        (await ReadCommandAsync(commandId)).Status.ShouldBe(BranchCommandStatus.Completed);
    }

    [Fact]
    public async Task Cancel_command_without_received_goods_should_cancel_on_box_and_replay()
    {
        var branch = await ArrangeBranchAsync();

        var commandId = await EnqueueAsync(branch, InventoryBranchCommandNames.CancelPurchaseOrder);
        (await ExecuteOnBoxAsync(branch)).IsSuccess.ShouldBeTrue();
        (await ReadOrderAsync(branch.OrderId)).Status.ShouldBe(PurchaseOrderStatus.Cancelled);

        var replay = await ReadOutboxEnvelopeAsync(branch);
        await RestoreCloudOrderAsync(branch.OrderId);

        var result = await GetRequiredService<ISyncCommandAppService>().SubmitAsync(replay);

        result.Error.ShouldBeNull();
        result.Accepted.ShouldBeTrue();
        (await ReadOrderAsync(branch.OrderId)).Status.ShouldBe(PurchaseOrderStatus.Cancelled);
        (await ReadCommandAsync(commandId)).Status.ShouldBe(BranchCommandStatus.Completed);
    }

    /// <summary>
    /// Yarış: kutu kısmi mal kabul yaptı, bulut bunu henüz görmeden iptal komutu bıraktı. Tek yazar
    /// kutu olduğu için komut kutuda reddedilir ve ret buluttaki komutun durumuna yansır.
    /// </summary>
    [Fact]
    public async Task Cancel_command_after_unreplayed_box_receipt_should_be_rejected_and_reported()
    {
        var branch = await ArrangeBranchAsync();
        await OnBoxAsync(branch, () => GetRequiredService<IGoodsReceiptAppService>()
            .CreateAsync(Receipt(branch, (branch.LineIds[0], 2m))));

        var commandId = await EnqueueAsync(branch, InventoryBranchCommandNames.CancelPurchaseOrder);
        var execution = await ExecuteOnBoxAsync(branch);

        execution.IsSuccess.ShouldBeFalse();
        var command = await ReadCommandAsync(commandId);
        command.Status.ShouldBe(BranchCommandStatus.Rejected);
        command.LastErrorCode.ShouldBe(InventoryErrorCodes.PurchaseOrderHasReceivedGoods);
        (await ReadOrderAsync(branch.OrderId)).Status.ShouldBe(PurchaseOrderStatus.Sent);
    }

    /// <summary>
    /// Sipariş kutuya tanım kanalıyla henüz inmeden gelen komut kalıcı reddedilmez; yeniden
    /// denenir ve kanal turundan sonra çalışabilir.
    /// </summary>
    [Fact]
    public async Task Command_for_order_not_yet_on_box_should_be_retried_not_rejected()
    {
        var branch = await ArrangeBranchAsync();
        var commandId = await EnqueueAsync(branch, InventoryBranchCommandNames.ClosePurchaseOrder);

        // Kutunun hâli: sipariş henüz inmedi.
        await WithUnfilteredUow(() =>
            GetRequiredService<IRepository<PurchaseOrder, Guid>>().HardDeleteAsync(x => x.Id == branch.OrderId));

        (await ExecuteOnBoxAsync(branch)).IsSuccess.ShouldBeFalse();

        (await ReadCommandAsync(commandId)).Status.ShouldBe(BranchCommandStatus.RetryScheduled);
    }

    /* ========================================
     * KURULUM
     * ======================================== */

    private sealed record BranchFixture(Guid BranchId, Guid UserId, Guid BoxId, string Credential,
        Guid TerminalId, Guid DefinitionId, Guid OrderId, int[] LineIds);

    /// <summary>
    /// Aktif kutulu şube ve kanalla kutuya inmiş gönderilmiş, iki satırlı sipariş. Komut kanalı ve
    /// kiracı ayarı açık.
    /// </summary>
    private async Task<BranchFixture> ArrangeBranchAsync()
    {
        var now = DateTime.Now;
        var branchId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        Guid boxId = default, terminalId = default, definitionId = default, orderId = default;
        string credential = string.Empty;

        await WithUow(async () =>
        {
            await GetRequiredService<OrganizationUnitManager>().CreateAsync(
                new OrganizationUnit(branchId, $"Satınalma şubesi {branchId:N}"));
            var user = new IdentityUser(userId, $"po-{userId:N}", $"{userId:N}@test.local");
            user.AddOrganizationUnit(branchId);
            await GetRequiredService<IRepository<IdentityUser, Guid>>().InsertAsync(user, autoSave: true);

            var day = new BusinessDay(Guid.NewGuid(), branchId, DateOnly.FromDateTime(now),
                now.AddHours(-1), userId) { CreationTime = now.AddHours(-1) };
            using (AsCloudWrite())
            {
                await GetRequiredService<IRepository<BusinessDay, Guid>>().InsertAsync(day, autoSave: true);
            }

            var definition = new IngredientDefinition(Guid.NewGuid(), $"Domates {suffix}", $"DOM-{suffix}",
                new UnitOfMeasure("kg", "Kilogram", UnitType.Weight));
            await GetRequiredService<IRepository<IngredientDefinition, Guid>>().InsertAsync(definition, autoSave: true);
            definitionId = definition.Id;

            var box = await GetRequiredService<BranchBoxManager>().CreateAsync(branchId, $"PO kutusu {suffix}");
            boxId = box.Id;
            var terminal = new HardwareTerminal(Guid.NewGuid(), branchId, box.Id, $"PO terminali {suffix}");
            await GetRequiredService<IRepository<HardwareTerminal, Guid>>().InsertAsync(terminal, autoSave: true);
            terminalId = terminal.Id;
        });
        await WithUow(async () =>
        {
            var supplier = new Supplier(Guid.NewGuid(), $"Tedarikçi {suffix}", "1234567890", $"SUP-{suffix}");
            await GetRequiredService<IRepository<Supplier, Guid>>().InsertAsync(supplier, autoSave: true);

            var order = new PurchaseOrder(Guid.NewGuid(), branchId, supplier.Id, $"PO-{suffix}", now, "TRY");
            order.AddLine(definitionId, 10m, "kg", 20m, 1m);
            order.AddLine(definitionId, 4m, "kg", 30m, 1m);
            order.SubmitForApproval();
            order.Approve(userId, now);
            order.MarkAsSent();
            await GetRequiredService<IRepository<PurchaseOrder, Guid>>().InsertAsync(order, autoSave: true);
            orderId = order.Id;
        });

        var manager = GetRequiredService<BranchBoxManager>();
        await WithUnfilteredUow(async () =>
        {
            var token = await manager.IssueEnrollmentTokenAsync(boxId);
            credential = (await manager.EnrollAsync(boxId, token)).Credential;
        });
        // Test host'unda kurulum paketi zorunlu değil: kayıt kutuyu doğrudan aktif yapar. Şubenin
        // sahipliğini aktivasyonun yaptığı gibi kutuya veriyoruz; bulut artık doğrudan yazamaz.
        await WithUnfilteredUow(() => GetRequiredService<BranchOperationStateManager>()
            .AssignBranchAuthorityAsync(branchId, boxId));

        await WithUow(() => GetRequiredService<ISettingManager>().SetAsync(
            SyncSettings.InventoryCommandRoutingEnabled, "true",
            ConfigurationSyncConsts.TenantProviderName, providerKey: null, forceToSet: true));

        var lineIds = (await ReadOrderAsync(orderId)).Lines.Select(x => x.Id).OrderBy(x => x).ToArray();

        return new BranchFixture(branchId, userId, boxId, credential, terminalId, definitionId, orderId, lineIds);
    }

    private static CreateGoodsReceiptDto Receipt(BranchFixture branch, params (int LineId, decimal Quantity)[] lines) => new()
    {
        PurchaseOrderId = branch.OrderId,
        ReceiptDate = DateTime.Now.Date,
        DocumentNumber = $"IRS-{Guid.NewGuid():N}"[..12],
        Lines = lines.Select(x => new CreateGoodsReceiptLineDto
        {
            PurchaseOrderLineId = x.LineId,
            Quantity = x.Quantity,
            UnitPrice = 20m,
            TaxRate = 1m,
            BatchNumber = "LOT-1"
        }).ToList()
    };

    /* ========================================
     * ŞUBE KOMUTU
     * ======================================== */

    /// <summary>Portal komutu kuyruğa bırakır (kullanıcı şubenin kullanıcısı).</summary>
    private async Task<Guid> EnqueueAsync(BranchFixture branch, string commandName)
    {
        Guid commandId = default;
        await WithUow(async () =>
        {
            GetRequiredService<IOrganizationUnitScopeProvider>()
                .CommitAccessibleOrganizationUnitIds(new[] { branch.BranchId });
            using var actor = GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(
                new ClaimsIdentity(new[] { new Claim(AbpClaimTypes.UserId, branch.UserId.ToString()) }, "portal")));

            var payload = JsonSerializer.Serialize(new BranchCommandInvocationDto
            {
                Arguments = { ["id"] = JsonSerializer.SerializeToElement(branch.OrderId) }
            }, new JsonSerializerOptions(JsonSerializerDefaults.Web));

            commandId = (await GetRequiredService<IBranchCommandAppService>().EnqueueAsync(new EnqueueBranchCommandDto
            {
                OrganizationUnitId = branch.BranchId,
                CommandName = commandName,
                PayloadJson = payload,
                IdempotencyKey = Guid.NewGuid().ToString("N"),
                AggregateId = branch.OrderId
            })).Id;
        });
        return commandId;
    }

    /// <summary>Kutunun komut işçisinin bir turu; çekme ve sonuç bildirme bulut servisine gider.</summary>
    private Task<BranchCommandExecutionResult> ExecuteOnBoxAsync(BranchFixture branch)
    {
        var service = new BranchCommandExecutionService(
            GetRequiredService<IServiceScopeFactory>(),
            new CloudBranchCommandClient(GetRequiredService<IServiceScopeFactory>(), branch.BoxId, branch.Credential),
            GetRequiredService<InventoryBranchCommandRegistry>(),
            Options.Create(new BranchCommandOptions
            {
                OrganizationUnitId = branch.BranchId,
                CloudBaseUrl = "https://bulut.test"
            }),
            GetRequiredService<DownstreamChannelStatus>());

        return service.RunOnceAsync();
    }

    private sealed class CloudBranchCommandClient : IBranchCommandClient
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly Guid _boxId;
        private readonly string _credential;

        public CloudBranchCommandClient(IServiceScopeFactory scopeFactory, Guid boxId, string credential)
        {
            _scopeFactory = scopeFactory;
            _boxId = boxId;
            _credential = credential;
        }

        public Task<BranchCommandEnvelopeDto> PullAsync(CancellationToken cancellationToken = default) =>
            InCloudAsync(cloud => cloud.PullAsync(new PullBranchCommandDto { BoxId = _boxId, Credential = _credential }));

        public async Task ReportAsync(ReportBranchCommandOutcomeDto input, CancellationToken cancellationToken = default)
        {
            input.BoxId = _boxId;
            input.Credential = _credential;
            await InCloudAsync(async cloud => { await cloud.ReportOutcomeAsync(input); return true; });
        }

        private async Task<T> InCloudAsync<T>(Func<IBranchCommandAppService, Task<T>> call)
        {
            using var scope = _scopeFactory.CreateScope();
            using var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
            var result = await call(scope.ServiceProvider.GetRequiredService<IBranchCommandAppService>());
            await uow.CompleteAsync();
            return result;
        }
    }

    /* ========================================
     * KUTU İSTEĞİ ve OUTBOX ZARFI
     * ======================================== */

    /// <summary>Kutunun tek bir isteği; dönüş outbox'a kaydedilen komutun zarfıdır.</summary>
    private async Task<SubmitSyncCommandDto> OnBoxAsync(BranchFixture branch, Func<Task> action)
    {
        var current = GetRequiredService<ICurrentOrganizationUnit>();
        var previous = current.Id;
        current.Change(branch.BranchId);
        try
        {
            await WithUow(async () =>
            {
                using var authority = GetRequiredService<IWriteAuthorityContext>()
                    .Change(WriteAuthority.Branch(branch.BranchId));
                using var actor = GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(
                    new ClaimsIdentity(new[] { new Claim(AbpClaimTypes.UserId, branch.UserId.ToString()) }, "box-pin")));
                using var terminal = GetRequiredService<ICurrentTerminal>().Change(branch.TerminalId, null);
                await action();
            });
        }
        finally { current.Change(previous); }

        return await ReadOutboxEnvelopeAsync(branch);
    }

    /// <summary>Şubenin son outbox kaydından kutunun gönderici istemcisinin kurduğu zarf.</summary>
    private async Task<SubmitSyncCommandDto> ReadOutboxEnvelopeAsync(BranchFixture branch)
    {
        SyncCommand recorded = null!;
        await WithUnfilteredUow(async () =>
        {
            var query = await GetRequiredService<IRepository<SyncCommand, Guid>>().GetQueryableAsync();
            recorded = await query.Where(x => x.OrganizationUnitId == branch.BranchId)
                .OrderByDescending(x => x.Seq).FirstAsync();
        });

        return new SubmitSyncCommandDto
        {
            CommandId = recorded.Id,
            PayloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(recorded.PayloadJson))),
            BoxId = branch.BoxId,
            Credential = branch.Credential,
            TenantId = recorded.TenantId,
            OrganizationUnitId = recorded.OrganizationUnitId,
            Seq = recorded.Seq,
            AggregateType = recorded.AggregateType,
            AggregateId = recorded.AggregateId,
            CommandName = recorded.CommandName,
            PayloadVersion = recorded.PayloadVersion,
            PayloadJson = recorded.PayloadJson,
            OccurredAt = recorded.OccurredAt,
            CatalogVersion = recorded.CatalogVersion,
            ActorUserId = recorded.ActorUserId,
            TerminalId = recorded.TerminalId,
            CausationCommandId = recorded.CausationCommandId
        };
    }

    /* ========================================
     * BULUTUN HÂLİNE DÖNDÜRME
     * ======================================== */

    /// <summary>Bulut kutunun mal kabulünü henüz görmedi: belge, stok etkileri ve teslim miktarları geri alınır.</summary>
    private async Task ForgetBoxReceiptsAsync(BranchFixture branch)
    {
        await WithUnfilteredUow(async () =>
        {
            await GetRequiredService<IRepository<GoodsReceipt, Guid>>()
                .HardDeleteAsync(x => x.PurchaseOrderId == branch.OrderId);

            var cards = await (await GetRequiredService<IRepository<Ingredient, Guid>>().GetQueryableAsync())
                .IgnoreQueryFilters()
                .Where(x => x.IngredientDefinitionId == branch.DefinitionId && x.OrganizationUnitId == branch.BranchId)
                .Select(x => x.Id).ToListAsync();
            await DeleteAsync<StockTransaction>(x => cards.Contains(x.IngredientId));
            await DeleteAsync<StockBatch>(x => cards.Contains(x.IngredientId));
            await DeleteAsync<IngredientCostHistory>(x => cards.Contains(x.IngredientId));
            await DeleteAsync<Ingredient>(x => cards.Contains(x.Id));
        });
        await RestoreCloudOrderAsync(branch.OrderId);
    }

    /// <summary>Sipariş buluttaki hâline döner: gönderilmiş, hiç teslim alınmamış.</summary>
    private Task RestoreCloudOrderAsync(Guid orderId) => WithUnfilteredUow(async () =>
    {
        var orders = GetRequiredService<IRepository<PurchaseOrder, Guid>>();
        var order = await orders.GetAsync(orderId, includeDetails: true);
        var db = await orders.GetDbContextAsync();
        db.Entry(order).Property(nameof(PurchaseOrder.Status)).CurrentValue = PurchaseOrderStatus.Sent;
        foreach (var line in order.Lines)
        {
            db.Entry(line).Property(nameof(PurchaseOrderLine.ReceivedQuantity)).CurrentValue = 0m;
        }
        await db.SaveChangesAsync();
    });

    /* ========================================
     * OKUMA ve YARDIMCILAR
     * ======================================== */

    private async Task<PurchaseOrder> ReadOrderAsync(Guid orderId)
    {
        PurchaseOrder order = null!;
        await WithUnfilteredUow(async () =>
            order = await GetRequiredService<IRepository<PurchaseOrder, Guid>>().GetAsync(orderId, includeDetails: true));
        return order;
    }

    private async Task<BranchCommand> ReadCommandAsync(Guid commandId)
    {
        BranchCommand command = null!;
        await WithUnfilteredUow(async () =>
            command = await GetRequiredService<IRepository<BranchCommand, Guid>>().GetAsync(commandId));
        return command;
    }

    private async Task DeleteAsync<T>(System.Linq.Expressions.Expression<Func<T, bool>> predicate)
        where T : class, Volo.Abp.Domain.Entities.IEntity<Guid>
    {
        var query = await GetRequiredService<IRepository<T, Guid>>().GetQueryableAsync();
        await query.IgnoreQueryFilters().Where(predicate).ExecuteDeleteAsync();
    }

    private async Task WithUow(Func<Task> action)
    {
        using var uow = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
        await action();
        await uow.CompleteAsync();
    }

    private async Task WithUnfilteredUow(Func<Task> action)
    {
        using var disabled = GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>();
        await WithUow(action);
    }
}
