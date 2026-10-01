using Restaurant.Shared.Data;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Services;
using Restaurant.Shared.Sync;
using Shouldly;
using System;
using System.Threading.Tasks;
using Volo.Abp;
using Xunit;

namespace Restaurant.Devices.Tests.DomainServices;

/// <summary>
/// bkz. REST-281 - kutu içi cihaz komut kuyruğu. Kuyruk davranışının veritabanına dokunan
/// tarafı: tekilleştirme, kiralama ve kira sahipliği kontrolü.
/// </summary>
public class DeviceCommandQueue_Tests : DevicesIntegrationTestBase
{
    private readonly DeviceCommandQueue _queue;
    private readonly ICurrentOrganizationUnit _currentOu;

    public DeviceCommandQueue_Tests()
    {
        _queue = GetRequiredService<DeviceCommandQueue>();
        _currentOu = GetRequiredService<ICurrentOrganizationUnit>();
    }

    /// <summary>
    /// At-least-once teslimin "deduplication" yarısı: çağıran ağ hatası sonrası tekrar denediğinde
    /// ikinci bir fiş veya ikinci bir tahsilat oluşmamalı.
    /// </summary>
    [Fact]
    public async Task Enqueue_Should_Be_Idempotent_For_Same_Key()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var key = $"idem-{Guid.NewGuid():N}";

            var first = await _queue.EnqueueAsync(Guid.NewGuid(), DeviceCommandType.Print, key, "{}");
            var second = await _queue.EnqueueAsync(Guid.NewGuid(), DeviceCommandType.Print, key, "{}");

            second.Id.ShouldBe(first.Id);
        });
    }

    [Fact]
    public async Task ClaimNext_Should_Return_Oldest_Pending_Command()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var enqueued = await _queue.EnqueueAsync(
                Guid.NewGuid(), DeviceCommandType.Print, $"idem-{Guid.NewGuid():N}", "{}");

            var claimed = await _queue.ClaimNextAsync("worker-1");

            claimed.ShouldNotBeNull();
            claimed!.Id.ShouldBe(enqueued.Id);
            claimed.Status.ShouldBe(DeviceCommandStatus.Claimed);
            claimed.LeaseOwner.ShouldBe("worker-1");
        });
    }

    [Fact]
    public async Task ClaimNext_Should_Return_Null_When_Queue_Is_Empty()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());

            var claimed = await _queue.ClaimNextAsync("worker-1");

            claimed.ShouldBeNull();
        });
    }

    [Fact]
    public async Task Replay_fiziksel_cihaz_komutu_uretmemeli()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            var context = GetRequiredService<IReplayContext>();
            using (context.Change(new ReplayOperation(Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow,
                System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>("{}"))))
            {
                (await _queue.EnqueueAsync(Guid.NewGuid(), DeviceCommandType.Print, $"replay-{Guid.NewGuid():N}", "{}"))
                    .ShouldBeNull();
            }
            (await _queue.ClaimNextAsync("worker")).ShouldBeNull();
        });
    }

    /// <summary>
    /// Kira başkasına geçtiyse eski sahibin geç gelen cevabı kabul edilmemeli - aksi hâlde aynı iş
    /// iki kez sonuçlandırılır.
    /// </summary>
    [Fact]
    public async Task Complete_Should_Be_Rejected_When_Lease_Belongs_To_Another_Worker()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            await _queue.EnqueueAsync(Guid.NewGuid(), DeviceCommandType.Print, $"idem-{Guid.NewGuid():N}", "{}");

            var claimed = await _queue.ClaimNextAsync("worker-1");

            var exception = await Assert.ThrowsAsync<BusinessException>(
                async () => await _queue.CompleteAsync(claimed!.Id, "worker-2"));

            exception.Code.ShouldBe(DevicesErrorCodes.DeviceCommandLeaseLost);
        });
    }

    /// <summary>Kuyruk derinliği heartbeat ile buluta bildirilir; yalnızca kendi şubesini sayar.</summary>
    [Fact]
    public async Task QueueDepth_Should_Count_Only_Current_Branch()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            var branchA = Guid.NewGuid();
            var branchB = Guid.NewGuid();

            _currentOu.Change(branchA);
            await _queue.EnqueueAsync(Guid.NewGuid(), DeviceCommandType.Print, $"idem-{Guid.NewGuid():N}", "{}");
            await _queue.EnqueueAsync(Guid.NewGuid(), DeviceCommandType.Print, $"idem-{Guid.NewGuid():N}", "{}");

            _currentOu.Change(branchB);
            await _queue.EnqueueAsync(Guid.NewGuid(), DeviceCommandType.Print, $"idem-{Guid.NewGuid():N}", "{}");

            (await _queue.GetQueueDepthAsync()).ShouldBe(1);

            _currentOu.Change(branchA);
            (await _queue.GetQueueDepthAsync()).ShouldBe(2);
        });
    }

    /// <summary>Tamamlanan iş kuyruk derinliğinden düşer, müdahale listesine de girmez.</summary>
    [Fact]
    public async Task Completed_Command_Should_Leave_The_Queue()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            await _queue.EnqueueAsync(Guid.NewGuid(), DeviceCommandType.Print, $"idem-{Guid.NewGuid():N}", "{}");

            var claimed = await _queue.ClaimNextAsync("worker-1");
            await _queue.CompleteAsync(claimed!.Id, "worker-1");

            (await _queue.GetQueueDepthAsync()).ShouldBe(0);
            (await _queue.GetNeedingAttentionAsync()).ShouldBeEmpty();
        });
    }

    /// <summary>Belirsiz sonuç kuyruktan çıkar ama operatörün müdahale listesinde görünür.</summary>
    [Fact]
    public async Task Unknown_Command_Should_Appear_In_Attention_List()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            _currentOu.Change(Guid.NewGuid());
            await _queue.EnqueueAsync(
                Guid.NewGuid(), DeviceCommandType.StartPayment, $"idem-{Guid.NewGuid():N}", "{}");

            var claimed = await _queue.ClaimNextAsync("worker-1");
            await _queue.MarkUnknownAsync(claimed!.Id, "worker-1", "cevap kayboldu");

            var needingAttention = await _queue.GetNeedingAttentionAsync();

            needingAttention.Count.ShouldBe(1);
            needingAttention[0].Status.ShouldBe(DeviceCommandStatus.Unknown);
        });
    }
}
