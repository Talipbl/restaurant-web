using System;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;
using Restaurant.Sync.Outbox;
using Restaurant.Sync.Tests.Outbox;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Xunit;

namespace Restaurant.Sync.Tests.Events.Dispatch;

/// <summary>
/// Kutu bir şubenin komut ve olaylarını tek sırayla gönderir: bulut eski yoldaki komutu yeniden
/// çalıştırırken yeni yoldan gelen veriye bakar (sayım açık siparişe ve malzeme bakiyesine). Kapanmış
/// kasa oturumu ve iş günü olayı da şubenin önceki olaylarını bekler: bulut kapanışta o verilerden
/// hesap yapar. Sıra şube başınadır.
/// </summary>
public class BranchSendOrder_Tests : SyncIntegrationTestBase
{
    private static readonly Guid OtherBranchId = Guid.Parse("55555555-5555-5555-5555-555555555555");

    private readonly SyncEventDispatchService _events;
    private readonly SyncCommandDispatchService _commands;
    private readonly FakeSyncEventClient _eventClient;
    private readonly FakeSyncCommandClient _commandClient;

    public BranchSendOrder_Tests()
    {
        _events = GetRequiredService<SyncEventDispatchService>();
        _commands = GetRequiredService<SyncCommandDispatchService>();
        _eventClient = GetRequiredService<FakeSyncEventClient>();
        _commandClient = GetRequiredService<FakeSyncCommandClient>();
        _eventClient.Reset();
        _commandClient.Reset();
    }

    /* AC-9 */

    [Fact]
    public async Task Should_Hold_Command_When_Earlier_Event_Is_Not_Yet_Accepted()
    {
        await ClearAsync();
        await WriteEventAsync(SyncTestData.BranchId, "StockTransaction/1", branchSeq: 1, SyncEventTypes.StockTransaction);
        await WriteCommandAsync(SyncTestData.BranchId, seq: 2, "StockCount", "StartStockCount");

        await _commands.RunOnceAsync();

        _commandClient.SentSequences.ShouldBeEmpty();

        await _events.RunOnceAsync();
        await _commands.RunOnceAsync();

        _eventClient.Sent.ShouldBe(new[] { ("StockTransaction/1", 1L) });
        _commandClient.SentSequences.ShouldBe(new long[] { 2 });
    }

    /* AC-10 */

    [Fact]
    public async Task Should_Hold_Event_When_Earlier_Command_Is_Not_Yet_Accepted()
    {
        await ClearAsync();
        await WriteCommandAsync(SyncTestData.BranchId, seq: 1, "StockCount", "StartStockCount");
        await WriteEventAsync(SyncTestData.BranchId, "StockTransaction/1", branchSeq: 2);

        (await _events.RunOnceAsync()).ShouldBe(0);

        _eventClient.Sent.ShouldBeEmpty();

        await _commands.RunOnceAsync();
        (await _events.RunOnceAsync()).ShouldBe(1);

        _commandClient.SentSequences.ShouldBe(new long[] { 1 });
        _eventClient.Sent.ShouldBe(new[] { ("StockTransaction/1", 1L) });
    }

    /* AC-11 */

    [Fact]
    public async Task Should_Hold_Later_Command_While_Cloud_Holds_The_Event()
    {
        await ClearAsync();
        await WriteEventAsync(SyncTestData.BranchId, "Order/1", branchSeq: 1);
        await WriteCommandAsync(SyncTestData.BranchId, seq: 2, "StockCount", "StartStockCount");
        _eventClient.Respond("Order/1", _ => SyncEventSendResult.TransientFailure("bağlı kayıt yok"));

        await _events.RunOnceAsync();
        await _commands.RunOnceAsync();

        _eventClient.Sent.ShouldBe(new[] { ("Order/1", 1L) });
        _commandClient.SentSequences.ShouldBeEmpty();
        (await CommandAsync(2)).Status.ShouldBe(SyncCommandStatus.Pending);
    }

    [Fact]
    public async Task Should_Hold_Later_Command_When_Event_Is_Rejected_Permanently()
    {
        await ClearAsync();
        await WriteEventAsync(SyncTestData.BranchId, "Order/1", branchSeq: 1);
        await WriteCommandAsync(SyncTestData.BranchId, seq: 2, "StockCount", "StartStockCount");
        _eventClient.Respond("Order/1", _ => SyncEventSendResult.PermanentFailure("bütünlük"));

        await _events.RunOnceAsync();
        await _commands.RunOnceAsync();

        _commandClient.SentSequences.ShouldBeEmpty();
    }

    /* AC-12 */

    [Fact]
    public async Task Should_Send_Branch_Command_And_Event_When_Another_Branch_Is_Held()
    {
        await ClearAsync();
        await WriteEventAsync(OtherBranchId, "Order/other", branchSeq: 1);
        await WriteCommandAsync(OtherBranchId, seq: 1, "StockCount", "StartStockCount");
        await WriteCommandAsync(SyncTestData.BranchId, seq: 2, "StockCount", "StartStockCount");
        await WriteEventAsync(SyncTestData.BranchId, "Order/own", branchSeq: 3);

        await _commands.RunOnceAsync();
        await _events.RunOnceAsync();

        _commandClient.SentSequences.ShouldBe(new long[] { 2 });
        _eventClient.Sent.ShouldBe(new[] { ("Order/own", 1L) });
    }

    /* Bulutta komutun baktığı veri, komuttan önce yazılmış olaydan gelir. */

    [Theory]
    [InlineData("Order", "StockCount", "StartStockCount")]
    [InlineData("StockTransaction", "StockCount", "StartStockCount")]
    public async Task Should_Send_Event_Before_Command_That_Reads_Its_Data(string eventType, string aggregateType, string commandName)
    {
        await ClearAsync();
        await WriteEventAsync(SyncTestData.BranchId, $"{eventType}/1", branchSeq: 1, eventType);
        await WriteCommandAsync(SyncTestData.BranchId, seq: 2, aggregateType, commandName);
        // Komut göndericisi önce çalışsa da olay gönderilmeden komut gitmez.
        await _commands.RunOnceAsync();
        var sentBeforeEvent = _commandClient.SentSequences.Count;
        await _events.RunOnceAsync();
        await _commands.RunOnceAsync();

        sentBeforeEvent.ShouldBe(0);
        _eventClient.Sent.ShouldBe(new[] { ($"{eventType}/1", 1L) });
        _commandClient.SentSequences.ShouldBe(new long[] { 2 });
    }

    /* ========================================
     * KAPANIŞ OLAYI ŞUBENİN ÖNCEKİ OLAYLARINI BEKLER
     * ======================================== */

    [Fact]
    public async Task Should_Hold_Cash_Session_Closing_Event_While_Earlier_Payment_Event_Is_Unsent()
    {
        await ClearAsync();
        await WriteEventAsync(SyncTestData.BranchId, "Payment/1", branchSeq: 1, SyncEventTypes.Payment);
        await WriteEventAsync(SyncTestData.BranchId, "CashSession/1", branchSeq: 2, SyncEventTypes.CashSession, waitsForBranch: true);
        _eventClient.Respond("Payment/1", _ => SyncEventSendResult.TransientFailure("ağ"));

        await _events.RunOnceAsync();

        _eventClient.Sent.ShouldBe(new[] { ("Payment/1", 1L) });
    }

    [Fact]
    public async Task Should_Send_Cash_Session_Closing_Event_After_Earlier_Payment_Event_Is_Accepted()
    {
        await ClearAsync();
        await WriteEventAsync(SyncTestData.BranchId, "Payment/1", branchSeq: 1, SyncEventTypes.Payment);
        await WriteEventAsync(SyncTestData.BranchId, "CashSession/1", branchSeq: 2, SyncEventTypes.CashSession, waitsForBranch: true);

        await _events.RunOnceAsync();
        await _events.RunOnceAsync();

        _eventClient.Sent.ShouldBe(new[] { ("Payment/1", 1L), ("CashSession/1", 1L) });
    }

    [Fact]
    public async Task Should_Hold_Business_Day_Closing_Event_While_Earlier_Order_Event_Is_Unsent()
    {
        await ClearAsync();
        await WriteEventAsync(SyncTestData.BranchId, "Order/1", branchSeq: 1);
        await WriteEventAsync(SyncTestData.BranchId, "BusinessDay/1", branchSeq: 2, SyncEventTypes.BusinessDay, waitsForBranch: true);
        _eventClient.Respond("Order/1", _ => SyncEventSendResult.TransientFailure("bağlı kayıt yok"));

        await _events.RunOnceAsync();

        _eventClient.Sent.ShouldBe(new[] { ("Order/1", 1L) });
    }

    [Fact]
    public async Task Should_Send_Order_Event_While_Business_Day_Closing_Event_Waits()
    {
        await ClearAsync();
        await WriteEventAsync(SyncTestData.BranchId, "Order/1", branchSeq: 1);
        await WriteEventAsync(SyncTestData.BranchId, "BusinessDay/1", branchSeq: 2, SyncEventTypes.BusinessDay, waitsForBranch: true);
        await WriteEventAsync(SyncTestData.BranchId, "Order/2", branchSeq: 3);
        _eventClient.Respond("Order/1", _ => SyncEventSendResult.TransientFailure("bağlı kayıt yok"));

        await _events.RunOnceAsync();

        _eventClient.Sent.OrderBy(x => x.Item1).ShouldBe(new[] { ("Order/1", 1L), ("Order/2", 1L) });
    }

    [Fact]
    public async Task Should_Hold_Closing_Event_While_Earlier_Event_Is_Rejected_Permanently()
    {
        await ClearAsync();
        await WriteEventAsync(SyncTestData.BranchId, "Order/1", branchSeq: 1);
        await WriteEventAsync(SyncTestData.BranchId, "BusinessDay/1", branchSeq: 2, SyncEventTypes.BusinessDay, waitsForBranch: true);
        _eventClient.Respond("Order/1", _ => SyncEventSendResult.PermanentFailure("bütünlük"));

        await _events.RunOnceAsync();
        await _events.RunOnceAsync();

        _eventClient.Sent.ShouldBe(new[] { ("Order/1", 1L) });
    }

    [Fact]
    public async Task Should_Send_Cash_Session_Opening_Event_While_Earlier_Order_Event_Is_Unsent()
    {
        await ClearAsync();
        await WriteEventAsync(SyncTestData.BranchId, "Order/1", branchSeq: 1);
        await WriteEventAsync(SyncTestData.BranchId, "CashSession/1", branchSeq: 2, SyncEventTypes.CashSession);
        _eventClient.Respond("Order/1", _ => SyncEventSendResult.TransientFailure("bağlı kayıt yok"));

        await _events.RunOnceAsync();

        _eventClient.Sent.OrderBy(x => x.Item1).ShouldBe(new[] { ("CashSession/1", 1L), ("Order/1", 1L) });
    }

    [Fact]
    public async Task Should_Send_Closing_Event_When_Only_Another_Branch_Has_Unsent_Event()
    {
        await ClearAsync();
        await WriteEventAsync(OtherBranchId, "Order/other", branchSeq: 1);
        await WriteEventAsync(SyncTestData.BranchId, "BusinessDay/1", branchSeq: 2, SyncEventTypes.BusinessDay, waitsForBranch: true);

        await _events.RunOnceAsync();

        _eventClient.Sent.ShouldBe(new[] { ("BusinessDay/1", 1L) });
    }

    /* Ortak sayaç */

    [Fact]
    public async Task Should_Number_Commands_And_Events_From_One_Branch_Counter()
    {
        var branchId = Guid.NewGuid();
        await WriteEventAsync(branchId, "Order/1", branchSeq: 7);
        await WriteCommandAsync(branchId, seq: 3, "StockCount", "StartStockCount");

        long first = 0, second = 0;
        await WithUnitOfWorkAsync(async () =>
        {
            var generator = GetRequiredService<ISyncCommandSequenceGenerator>();
            first = await generator.NextAsync(null, branchId);
            second = await generator.NextAsync(null, branchId);
        });

        first.ShouldBe(8);
        second.ShouldBe(9);
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private Task ClearAsync()
    {
        return WithUnitOfWorkAsync(async () =>
        {
            using (GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>())
            {
                var commands = GetRequiredService<IRepository<SyncCommand, Guid>>();
                await commands.DeleteManyAsync(await commands.GetListAsync(), autoSave: true);
                var events = GetRequiredService<IRepository<SyncEventOutbox, Guid>>();
                await events.DeleteManyAsync(await events.GetListAsync(), autoSave: true);
            }
        });
    }

    private Task WriteEventAsync(Guid branchId, string streamId, long branchSeq, string eventType = SyncEventTypes.Order,
        bool waitsForBranch = false)
    {
        var body = new BootstrapRow();
        body.Values["Id"] = System.Text.Json.JsonSerializer.SerializeToElement(streamId);
        var @event = new SyncEventOutbox(
            Guid.NewGuid(), null, branchId, streamId, 1, branchSeq, eventType, 1,
            DateTime.UtcNow.AddMinutes(-1), null, null, null, body, waitsForBranch);
        return WithUnitOfWorkAsync(() => GetRequiredService<IRepository<SyncEventOutbox, Guid>>()
            .InsertAsync(@event, autoSave: true));
    }

    private Task WriteCommandAsync(Guid branchId, long seq, string aggregateType, string commandName)
    {
        var command = new SyncCommand(
            Guid.NewGuid(), branchId, seq, aggregateType, Guid.NewGuid(), commandName, 1, "{}",
            DateTime.UtcNow.AddMinutes(-1), null, null, null);
        return WithUnitOfWorkAsync(() => GetRequiredService<IRepository<SyncCommand, Guid>>()
            .InsertAsync(command, autoSave: true));
    }

    private async Task<SyncCommand> CommandAsync(long seq)
    {
        SyncCommand result = null!;
        await WithUnitOfWorkAsync(async () =>
            result = await GetRequiredService<IRepository<SyncCommand, Guid>>().FirstAsync(x => x.Seq == seq));
        return result;
    }
}
