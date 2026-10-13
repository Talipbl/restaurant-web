using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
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
using Restaurant.Inventory.Dtos.SupplierReturnDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Shared.Authority;
using Restaurant.Shared.Data;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.BranchCommands;
using Restaurant.Sync.Configuration;
using Restaurant.Sync.Dtos;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;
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

namespace Restaurant.Sync.Tests.Events.Ingest;

/// <summary>
/// Gönderilmiş satınalma siparişinin şube tarafı uçtan uca: kutuda mal kabul, tedarikçi iadesi ve
/// buluttan şube komutu olarak gelen kapatma/iptal olay olarak yazılır ve bulutta yansıtılır.
///
/// <para>
/// Test host'u tek veritabanıdır. Kutu işlemi yapıldıktan sonra bulutun henüz görmediği kayıtlar
/// (mal kabul belgesi, stok kartı ve partileri, sipariş satırlarının teslim miktarı ve durumu) eski
/// hâline döndürülür; olaylar bunları bulutta yeniden kurmak zorundadır.
/// </para>
/// </summary>
public class InventoryEvents_Tests : SyncIntegrationTestBase
{
    /// <summary>Olay zarfı kiracı ister; düzenek ve kutu işlemleri bu kiracıda çalışır.</summary>
    private readonly Guid _tenantId = Guid.NewGuid();

    [Fact]
    public async Task Should_Write_Events_And_No_Command_When_Goods_Receipt_Is_Created_On_Box()
    {
        var branch = await ArrangeBranchAsync();

        await OnBoxAsync(branch, () => GetRequiredService<IGoodsReceiptAppService>()
            .CreateAsync(Receipt(branch, (branch.LineIds[0], 5m))));

        (await CommandsAsync(branch)).ShouldBeEmpty();
        var events = await EventsAsync(branch);
        events.Select(x => x.EventType).Distinct().OrderBy(x => x, StringComparer.Ordinal).ShouldBe(new[]
        {
            SyncEventTypes.GoodsReceipt, SyncEventTypes.PurchaseOrder, SyncEventTypes.StockTransaction
        });
        var movement = Body(events.Single(x => x.EventType == SyncEventTypes.StockTransaction));
        movement.Values["Type"].GetInt32().ShouldBe((int)StockTransactionType.Purchase);
        movement.Values["BatchNumber"].GetString().ShouldBe("LOT-1");
        movement.Values["IngredientUnitCostAfter"].GetDecimal().ShouldBe(20m);
    }

    [Fact]
    public async Task Should_Rebuild_Order_Receipt_Card_And_Batch_In_Cloud_When_Box_Receipt_Is_Ingested()
    {
        var branch = await ArrangeBranchAsync();
        await OnBoxAsync(branch, () => GetRequiredService<IGoodsReceiptAppService>()
            .CreateAsync(Receipt(branch, (branch.LineIds[0], 5m), (branch.LineIds[1], 1m))));
        var boxCard = await ReadCardAsync(branch);
        var boxBatches = await ReadBatchesAsync(boxCard.Id);
        var receiptId = AggregateIdOf((await EventsAsync(branch)).Single(x => x.EventType == SyncEventTypes.GoodsReceipt));

        await ForgetBoxReceiptsAsync(branch);
        await IngestAsync(branch);

        var order = await ReadOrderAsync(branch.OrderId);
        order.Lines.Single(x => x.Id == branch.LineIds[0]).ReceivedQuantity.ShouldBe(5m);
        order.Lines.Single(x => x.Id == branch.LineIds[1]).ReceivedQuantity.ShouldBe(1m);
        order.Status.ShouldBe(PurchaseOrderStatus.Sent);
        (await ReadReceiptAsync(receiptId)).Lines.Count.ShouldBe(2);

        var cloudCard = await ReadCardAsync(branch);
        cloudCard.CurrentStock.ShouldBe(boxCard.CurrentStock);
        cloudCard.UnitCost.ShouldBe(boxCard.UnitCost);
        var cloudBatches = await ReadBatchesAsync(cloudCard.Id);
        cloudBatches.Select(x => (x.Id, x.BatchNumber, x.Quantity))
            .ShouldBe(boxBatches.Select(x => (x.Id, x.BatchNumber, x.Quantity)), ignoreOrder: true);
    }

    [Fact]
    public async Task Should_Match_Box_Card_Cost_And_Batches_When_Supplier_Return_Drawn_From_Two_Batches_Is_Ingested()
    {
        var branch = await ArrangeBranchAsync();
        // 5 kg 20'den A partisi, 1 kg 30'dan daha erken bozulan B partisi; ortalama (100 + 30) / 6.
        await OnBoxAsync(branch, () => GetRequiredService<IGoodsReceiptAppService>().CreateAsync(
            Receipt(branch, unitPrice: 20m, batchNumber: "LOT-A", expiration: DateTime.Today.AddDays(20), (branch.LineIds[0], 5m))));
        await OnBoxAsync(branch, () => GetRequiredService<IGoodsReceiptAppService>().CreateAsync(
            Receipt(branch, unitPrice: 30m, batchNumber: "LOT-B", expiration: DateTime.Today.AddDays(5), (branch.LineIds[1], 1m))));
        var firstReceipt = await ReadReceiptAsync(AggregateIdOf((await EventsAsync(branch))
            .First(x => x.EventType == SyncEventTypes.GoodsReceipt)));

        // İade A'nın kabul fiyatıyla değerlenir ve FEFO ile önce B'den, sonra A'dan düşer.
        await OnBoxAsync(branch, () => GetRequiredService<ISupplierReturnAppService>().CreateAsync(new CreateSupplierReturnDto
        {
            GoodsReceiptId = firstReceipt.Id,
            ReturnDate = DateTime.Now.Date,
            DocumentNumber = $"IAD-{Guid.NewGuid():N}"[..12],
            Lines =
            {
                new CreateSupplierReturnLineDto
                {
                    GoodsReceiptLineId = firstReceipt.Lines.Single().Id,
                    Quantity = 5m,
                    ReasonType = SupplierReturnReasonType.Damaged
                }
            }
        }));

        var returns = (await EventsAsync(branch)).Select(Body)
            .Where(x => x.Values.TryGetValue("Type", out var type) && type.GetInt32() == (int)StockTransactionType.SupplierReturn)
            .ToList();
        returns.Select(x => x.Values["BatchNumber"].GetString()).ShouldBe(new[] { "LOT-B", "LOT-A" }, ignoreOrder: true);
        returns.Sum(x => x.Values["Quantity"].GetDecimal()).ShouldBe(-5m);
        var boxCard = await ReadCardAsync(branch);
        boxCard.UnitCost.ShouldBe(30m);
        returns.ShouldAllBe(x => x.Values["IngredientUnitCostAfter"].GetDecimal() == 30m);
        var boxBatches = await ReadBatchesAsync(boxCard.Id);
        (await ReturnCostHistoryCountAsync(boxCard.Id)).ShouldBe(1);

        await ForgetBoxReceiptsAsync(branch);
        await IngestAsync(branch);

        var cloudCard = await ReadCardAsync(branch);
        cloudCard.CurrentStock.ShouldBe(boxCard.CurrentStock);
        cloudCard.UnitCost.ShouldBe(boxCard.UnitCost);
        (await ReadBatchesAsync(cloudCard.Id)).Select(x => (x.Id, x.BatchNumber, x.Quantity))
            .ShouldBe(boxBatches.Select(x => (x.Id, x.BatchNumber, x.Quantity)), ignoreOrder: true);
        (await ReturnCostHistoryCountAsync(cloudCard.Id)).ShouldBe(1);
    }

    [Fact]
    public async Task Should_Point_To_Receipt_Line_By_Key_When_Supplier_Return_Is_Created_On_Box()
    {
        var branch = await ArrangeBranchAsync();
        await OnBoxAsync(branch, () => GetRequiredService<IGoodsReceiptAppService>()
            .CreateAsync(Receipt(branch, (branch.LineIds[0], 5m))));
        var receipt = await ReadReceiptAsync(AggregateIdOf((await EventsAsync(branch))
            .Single(x => x.EventType == SyncEventTypes.GoodsReceipt)));

        await OnBoxAsync(branch, () => GetRequiredService<ISupplierReturnAppService>().CreateAsync(new CreateSupplierReturnDto
        {
            GoodsReceiptId = receipt.Id,
            ReturnDate = DateTime.Now.Date,
            DocumentNumber = $"IAD-{Guid.NewGuid():N}"[..12],
            Lines =
            {
                new CreateSupplierReturnLineDto
                {
                    GoodsReceiptLineId = receipt.Lines.Single().Id,
                    Quantity = 2m,
                    ReasonType = SupplierReturnReasonType.Damaged
                }
            }
        }));

        var events = await EventsAsync(branch);
        var line = Body(events.Single(x => x.EventType == SyncEventTypes.SupplierReturn)).Owned["Lines"].Single();
        line.Values["GoodsReceiptLineKey"].GetGuid().ShouldBe(receipt.Lines.Single().LineKey);
        events.Select(Body).Count(x => x.Values.TryGetValue("Type", out var type) &&
                                       type.GetInt32() == (int)StockTransactionType.SupplierReturn).ShouldBe(1);
    }

    [Fact]
    public async Task Should_Close_Order_In_Cloud_And_Complete_Command_When_Portal_Close_Runs_On_Box()
    {
        var branch = await ArrangeBranchAsync();

        var commandId = await EnqueueAsync(branch, InventoryBranchCommandNames.ClosePurchaseOrder, Id(branch));
        (await ExecuteOnBoxAsync(branch)).Error.ShouldBeNull();
        (await ReadCommandAsync(commandId)).Status.ShouldBe(BranchCommandStatus.AwaitingReplay);

        var closed = (await EventsAsync(branch)).Single(x => x.EventType == SyncEventTypes.PurchaseOrder);
        closed.CausationId.ShouldBe(commandId);
        Body(closed).Values["Status"].GetInt32().ShouldBe((int)PurchaseOrderStatus.Closed);
        await RestoreCloudOrderAsync(branch.OrderId);

        await IngestAsync(branch);

        (await ReadOrderAsync(branch.OrderId)).Status.ShouldBe(PurchaseOrderStatus.Closed);
        (await ReadCommandAsync(commandId)).Status.ShouldBe(BranchCommandStatus.Completed);
    }

    [Fact]
    public async Task Should_Cancel_Order_In_Cloud_When_Portal_Cancel_Runs_On_Box_Without_Receipts()
    {
        var branch = await ArrangeBranchAsync();

        var commandId = await EnqueueAsync(branch, InventoryBranchCommandNames.CancelPurchaseOrder, Id(branch));
        (await ExecuteOnBoxAsync(branch)).IsSuccess.ShouldBeTrue();
        Body((await EventsAsync(branch)).Single(x => x.EventType == SyncEventTypes.PurchaseOrder))
            .Values["Status"].GetInt32().ShouldBe((int)PurchaseOrderStatus.Cancelled);
        await RestoreCloudOrderAsync(branch.OrderId);

        await IngestAsync(branch);

        (await ReadOrderAsync(branch.OrderId)).Status.ShouldBe(PurchaseOrderStatus.Cancelled);
        (await ReadCommandAsync(commandId)).Status.ShouldBe(BranchCommandStatus.Completed);
    }

    [Fact]
    public async Task Should_Complete_Goods_Receipt_Command_When_Its_Events_Are_Applied()
    {
        var branch = await ArrangeBranchAsync();
        var input = JsonSerializer.SerializeToElement(Receipt(branch, (branch.LineIds[0], 3m)),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        var commandId = await EnqueueAsync(branch, InventoryBranchCommandNames.CreateGoodsReceipt,
            new Dictionary<string, JsonElement> { ["input"] = input });
        (await ExecuteOnBoxAsync(branch)).Error.ShouldBeNull();
        (await EventsAsync(branch)).ShouldAllBe(x => x.CausationId == commandId);
        await ForgetBoxReceiptsAsync(branch);

        await IngestAsync(branch);

        (await ReadCommandAsync(commandId)).Status.ShouldBe(BranchCommandStatus.Completed);
        (await ReadOrderAsync(branch.OrderId)).Lines.Single(x => x.Id == branch.LineIds[0]).ReceivedQuantity.ShouldBe(3m);
    }

    /// <summary>
    /// Yarış: kutu kısmi mal kabul yaptı, bulut bunu henüz görmeden iptal komutu bıraktı. Tek yazar
    /// kutu olduğu için komut kutuda reddedilir ve ret buluttaki komutun durumuna yansır.
    /// </summary>
    [Fact]
    public async Task Should_Reject_And_Report_Cancel_Command_When_Box_Has_Received_Goods()
    {
        var branch = await ArrangeBranchAsync();
        await OnBoxAsync(branch, () => GetRequiredService<IGoodsReceiptAppService>()
            .CreateAsync(Receipt(branch, (branch.LineIds[0], 2m))));

        var commandId = await EnqueueAsync(branch, InventoryBranchCommandNames.CancelPurchaseOrder, Id(branch));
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
    public async Task Should_Retry_Command_When_Order_Is_Not_Yet_On_Box()
    {
        var branch = await ArrangeBranchAsync();
        var commandId = await EnqueueAsync(branch, InventoryBranchCommandNames.ClosePurchaseOrder, Id(branch));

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
                new OrganizationUnit(branchId, $"Satınalma şubesi {branchId:N}", tenantId: _tenantId));
            var user = new IdentityUser(userId, $"po-{userId:N}", $"{userId:N}@test.local", _tenantId);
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
        // Sipariş bulutta hazırlanıp gönderilmiş ve kutuya tanım kanalıyla inmiştir; kutunun işlemi değildir.
        using (AsCloudWrite())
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

    private static CreateGoodsReceiptDto Receipt(BranchFixture branch, params (int LineId, decimal Quantity)[] lines) =>
        Receipt(branch, 20m, "LOT-1", null, lines);

    private static CreateGoodsReceiptDto Receipt(BranchFixture branch, decimal unitPrice, string batchNumber, DateTime? expiration,
        params (int LineId, decimal Quantity)[] lines) => new()
    {
        PurchaseOrderId = branch.OrderId,
        ReceiptDate = DateTime.Now.Date,
        DocumentNumber = $"IRS-{Guid.NewGuid():N}"[..12],
        Lines = lines.Select(x => new CreateGoodsReceiptLineDto
        {
            PurchaseOrderLineId = x.LineId,
            Quantity = x.Quantity,
            UnitPrice = unitPrice,
            TaxRate = 1m,
            BatchNumber = batchNumber,
            ExpirationDate = expiration
        }).ToList()
    };

    /* ========================================
     * ŞUBE KOMUTU
     * ======================================== */

    /// <summary>Portal komutu kuyruğa bırakır (kullanıcı şubenin kullanıcısı).</summary>
    private async Task<Guid> EnqueueAsync(BranchFixture branch, string commandName, Dictionary<string, JsonElement> arguments)
    {
        Guid commandId = default;
        await WithUow(async () =>
        {
            GetRequiredService<IOrganizationUnitScopeProvider>()
                .CommitAccessibleOrganizationUnitIds(new[] { branch.BranchId });
            using var actor = GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(
                new ClaimsIdentity(new[] { new Claim(AbpClaimTypes.UserId, branch.UserId.ToString()) }, "portal")));

            var invocation = new BranchCommandInvocationDto();
            foreach (var (name, value) in arguments)
            {
                invocation.Arguments[name] = value;
            }

            var payload = JsonSerializer.Serialize(invocation, new JsonSerializerOptions(JsonSerializerDefaults.Web));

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
                TenantId = _tenantId,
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
     * KUTU İSTEĞİ, OLAYLAR ve ALIM
     * ======================================== */

    /// <summary>Kutunun tek bir isteği: şube, yazma otoritesi, kullanıcı ve terminal kutudaki gibi.</summary>
    private async Task OnBoxAsync(BranchFixture branch, Func<Task> action)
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
    }

    private async Task<List<SyncCommand>> CommandsAsync(BranchFixture branch)
    {
        List<SyncCommand> commands = null!;
        await WithUnfilteredUow(async () =>
            commands = await GetRequiredService<IRepository<SyncCommand, Guid>>()
                .GetListAsync(x => x.OrganizationUnitId == branch.BranchId));
        return commands;
    }

    /// <summary>Şubenin kutudaki olayları, gönderim sırasıyla.</summary>
    private async Task<List<SyncEventOutbox>> EventsAsync(BranchFixture branch)
    {
        List<SyncEventOutbox> events = null!;
        await WithUnfilteredUow(async () =>
            events = (await GetRequiredService<IRepository<SyncEventOutbox, Guid>>().GetQueryableAsync())
                .Where(x => x.OrganizationUnitId == branch.BranchId).OrderBy(x => x.BranchSeq).ToList());
        return events;
    }

    /// <summary>Kutunun göndericisinin yaptığı gibi şubenin olaylarını sırayla bulutun olay ucuna gönderir.</summary>
    private async Task IngestAsync(BranchFixture branch)
    {
        foreach (var @event in await EventsAsync(branch))
        {
            var result = await GetRequiredService<ISyncEventAppService>().SubmitAsync(
                HttpSyncEventClient.ToRequest(@event.ToEvent(branch.BoxId), branch.Credential));
            result.Error.ShouldBeNull($"{@event.StreamId}#{@event.StreamSeq}");
            result.Accepted.ShouldBeTrue();
        }
    }

    private static BootstrapRow Body(SyncEventOutbox @event) =>
        JsonSerializer.Deserialize<BootstrapRow>(@event.BodyJson, BootstrapJson.Options)!;

    private static Dictionary<string, JsonElement> Id(BranchFixture branch) =>
        new() { ["id"] = JsonSerializer.SerializeToElement(branch.OrderId) };

    /* ========================================
     * BULUTUN HÂLİNE DÖNDÜRME
     * ======================================== */

    /// <summary>Bulut kutunun mal kabulünü henüz görmedi: belge, stok etkileri ve teslim miktarları geri alınır.</summary>
    private async Task ForgetBoxReceiptsAsync(BranchFixture branch)
    {
        using (AsCloudWrite())
        await WithUnfilteredUow(async () =>
        {
            await DeleteAsync<SupplierReturn>(x => x.OrganizationUnitId == branch.BranchId);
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
    private async Task RestoreCloudOrderAsync(Guid orderId)
    {
        using (AsCloudWrite())
        await WithUnfilteredUow(async () =>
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
    }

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

    private async Task<GoodsReceipt> ReadReceiptAsync(Guid receiptId)
    {
        GoodsReceipt receipt = null!;
        await WithUnfilteredUow(async () =>
            receipt = await GetRequiredService<IRepository<GoodsReceipt, Guid>>().GetAsync(receiptId, includeDetails: true));
        return receipt;
    }

    private async Task<Ingredient> ReadCardAsync(BranchFixture branch)
    {
        Ingredient card = null!;
        await WithUnfilteredUow(async () =>
            card = await GetRequiredService<IRepository<Ingredient, Guid>>().GetAsync(x =>
                x.IngredientDefinitionId == branch.DefinitionId && x.OrganizationUnitId == branch.BranchId));
        return card;
    }

    private async Task<List<StockBatch>> ReadBatchesAsync(Guid cardId)
    {
        List<StockBatch> batches = null!;
        await WithUnfilteredUow(async () =>
            batches = await GetRequiredService<IRepository<StockBatch, Guid>>().GetListAsync(x => x.IngredientId == cardId));
        return batches;
    }

    private async Task<int> ReturnCostHistoryCountAsync(Guid cardId)
    {
        var count = 0;
        await WithUnfilteredUow(async () => count = await GetRequiredService<IRepository<IngredientCostHistory, Guid>>()
            .CountAsync(x => x.IngredientId == cardId && x.TransactionType == StockTransactionType.SupplierReturn));
        return count;
    }

    private static Guid AggregateIdOf(SyncEventOutbox @event) =>
        Guid.Parse(@event.StreamId[(@event.StreamId.IndexOf('/') + 1)..]);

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
        using var tenant = GetRequiredService<Volo.Abp.MultiTenancy.ICurrentTenant>().Change(_tenantId);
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
