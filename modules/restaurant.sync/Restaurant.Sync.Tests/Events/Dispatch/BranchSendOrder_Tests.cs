using System;
using System.Linq;
using System.Threading.Tasks;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;
using Restaurant.Sync.Outbox;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Xunit;

namespace Restaurant.Sync.Tests.Events.Dispatch;

/// <summary>
/// Kapanmış kasa oturumu ve iş günü olayı şubenin önceki olaylarını bekler: bulut kapanışta o
/// verilerden hesap yapar. Sıra şube başınadır.
/// </summary>
public class BranchSendOrder_Tests : SyncIntegrationTestBase
{
    private static readonly Guid OtherBranchId = Guid.Parse("55555555-5555-5555-5555-555555555555");

    private readonly SyncEventDispatchService _events;
    private readonly FakeSyncEventClient _eventClient;

    public BranchSendOrder_Tests()
    {
        _events = GetRequiredService<SyncEventDispatchService>();
        _eventClient = GetRequiredService<FakeSyncEventClient>();
        _eventClient.Reset();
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

    /* Şube sırası */

    // Sayaç süreç içinde tutulur; ilk kez kullanılan şube, yeniden başlatılmış kutunun durumudur.
    [Fact]
    public async Task Should_Continue_Branch_Sequence_From_Event_Outbox_After_Restart()
    {
        var branchId = Guid.NewGuid();
        await WriteEventAsync(branchId, "Order/1", branchSeq: 7);
        await WriteEventAsync(branchId, "Order/2", branchSeq: 3);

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
}
