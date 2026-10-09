using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Organizations;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Sync.Tests.Events.Dispatch;

/// <summary>
/// Gönderici akış bazında sıra tutar: aynı akışta önceki olay kabul edilmeden sonraki gitmez, bir
/// akışın beklemesi ya da durması diğer akışları durdurmaz.
/// </summary>
public class SyncEventDispatch_Tests : SyncIntegrationTestBase
{
    private const string StreamA = "Order/aaaaaaaa-0000-0000-0000-000000000001";
    private const string StreamB = "Order/bbbbbbbb-0000-0000-0000-000000000002";

    private readonly SyncEventDispatchService _dispatch;
    private readonly FakeSyncEventClient _client;

    public SyncEventDispatch_Tests()
    {
        GetRequiredService<IOptions<SyncEventSyncOptions>>().Value.Enabled = true;
        _dispatch = GetRequiredService<SyncEventDispatchService>();
        _client = GetRequiredService<FakeSyncEventClient>();
        _client.Reset();
    }

    /* AC-16 */

    [Fact]
    public async Task The_second_event_of_a_stream_should_not_be_sent_before_the_first_is_accepted()
    {
        await WriteAsync(StreamA, 1);
        await WriteAsync(StreamA, 2);
        _client.Respond(StreamA, e => e.StreamSeq == 1
            ? SyncEventSendResult.TransientFailure("bulut meşgul")
            : SyncEventSendResult.Success());

        await _dispatch.RunOnceAsync();

        _client.Sent.ShouldBe(new[] { (StreamA, 1L) });
    }

    [Fact]
    public async Task Events_of_a_stream_should_be_sent_in_sequence_order()
    {
        await WriteAsync(StreamA, 2);
        await WriteAsync(StreamA, 1);
        await WriteAsync(StreamA, 3);

        (await _dispatch.RunOnceAsync()).ShouldBe(3);

        _client.Sent.ShouldBe(new[] { (StreamA, 1L), (StreamA, 2L), (StreamA, 3L) });
    }

    /* AC-17 */

    [Fact]
    public async Task While_stream_A_waits_on_a_transient_rejection_stream_B_should_be_sent_and_accepted()
    {
        await WriteAsync(StreamA, 1);
        await WriteAsync(StreamB, 1);
        await WriteAsync(StreamB, 2);
        _client.Respond(StreamA, _ => SyncEventSendResult.TransientFailure("sıra boşluğu"));

        await _dispatch.RunOnceAsync();

        _client.Sent.Where(x => x.StreamId == StreamB).Select(x => x.StreamSeq).ShouldBe(new long[] { 1, 2 });
        (await ReadAsync(StreamB, 2)).Status.ShouldBe(SyncEventOutboxStatus.Sent);
        (await ReadAsync(StreamA, 1)).Status.ShouldBe(SyncEventOutboxStatus.Pending);
    }

    /* AC-18 */

    [Fact]
    public async Task While_stream_A_is_stopped_by_a_permanent_rejection_stream_B_should_be_sent()
    {
        await WriteAsync(StreamA, 1);
        await WriteAsync(StreamA, 2);
        await WriteAsync(StreamB, 1);
        _client.Respond(StreamA, _ => SyncEventSendResult.PermanentFailure("bütünlük"));

        await _dispatch.RunOnceAsync();

        _client.Sent.ShouldContain((StreamB, 1L));
        _client.Sent.ShouldNotContain((StreamA, 2L));
        (await ReadAsync(StreamA, 1)).Status.ShouldBe(SyncEventOutboxStatus.Rejected);
        (await ReadAsync(StreamA, 2)).Status.ShouldBe(SyncEventOutboxStatus.Pending);
    }

    /* AC-19a */

    [Fact]
    public async Task An_event_rejected_transiently_should_not_be_resent_before_fifteen_seconds()
    {
        await WriteAsync(StreamA, 1);
        _client.Respond(StreamA, _ => SyncEventSendResult.TransientFailure("bulut meşgul"));

        await _dispatch.RunOnceAsync();
        await _dispatch.RunOnceAsync();

        _client.Sent.Count.ShouldBe(1);
        var stored = await ReadAsync(StreamA, 1);
        (stored.NextAttemptAt!.Value - stored.LastAttemptAt!.Value).ShouldBe(TimeSpan.FromSeconds(15));
    }

    /* AC-19b */

    [Fact]
    public void Successive_transient_rejections_should_double_the_wait_up_to_fifteen_minutes()
    {
        var @event = NewEvent(StreamA, 1);
        var now = new DateTime(2026, 10, 9, 12, 0, 0, DateTimeKind.Utc);
        var waits = Enumerable.Range(0, 9).Select(_ =>
        {
            @event.FailTransient("bulut meşgul", now, TimeSpan.FromSeconds(15), TimeSpan.FromMinutes(15));
            return @event.NextAttemptAt!.Value - now;
        }).Select(x => (int)x.TotalSeconds).ToList();

        waits.ShouldBe(new[] { 15, 30, 60, 120, 240, 480, 900, 900, 900 });
        @event.IsDue(now.AddSeconds(899)).ShouldBeFalse();
        @event.IsDue(now.AddSeconds(900)).ShouldBeTrue();
    }

    /* AC-20a */

    [Fact]
    public async Task A_stream_stopped_by_a_permanent_rejection_should_show_in_channel_metrics()
    {
        await WriteAsync(StreamA, 1);
        await WriteAsync(StreamA, 2);
        await WriteAsync(StreamB, 1);
        _client.Respond(StreamA, _ => SyncEventSendResult.PermanentFailure("bütünlük"));
        _client.Respond(StreamB, _ => SyncEventSendResult.TransientFailure("bulut meşgul"));

        await _dispatch.RunOnceAsync();

        var metrics = await GetRequiredService<ISyncEventMetricsProvider>().GetAsync();
        metrics.RejectedStreamCount.ShouldBe(1);
        metrics.PendingCount.ShouldBe(1);
        metrics.LastError.ShouldNotBeNull();
    }

    /* AC-20b */

    [Fact]
    public async Task A_permanently_rejected_event_should_not_be_resent_even_after_fifteen_minutes()
    {
        await WriteAsync(StreamA, 1);
        _client.Respond(StreamA, _ => SyncEventSendResult.PermanentFailure("bütünlük"));

        await _dispatch.RunOnceAsync();
        _client.Reset();
        await _dispatch.RunOnceAsync();

        _client.Sent.ShouldBeEmpty();
        var stored = await ReadAsync(StreamA, 1);
        stored.IsDue(stored.LastAttemptAt!.Value.AddMinutes(15)).ShouldBeFalse();
        stored.IsDue(stored.LastAttemptAt!.Value.AddDays(1)).ShouldBeFalse();
    }

    [Fact]
    public async Task With_the_pipeline_disabled_nothing_should_be_sent()
    {
        await WriteAsync(StreamA, 1);
        GetRequiredService<IOptions<SyncEventSyncOptions>>().Value.Enabled = false;

        (await _dispatch.RunOnceAsync()).ShouldBe(0);

        _client.Sent.ShouldBeEmpty();
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private static SyncEventOutbox NewEvent(string streamId, long seq)
    {
        var body = new BootstrapRow();
        body.Values["Id"] = System.Text.Json.JsonSerializer.SerializeToElement(streamId);
        return new SyncEventOutbox(
            Guid.NewGuid(), null, SyncTestData.BranchId, streamId, seq, SyncEventTypes.Order, 1,
            DateTime.UtcNow.AddSeconds(seq), null, null, null, body);
    }

    private Task WriteAsync(string streamId, long seq) =>
        WithUnitOfWorkAsync(() => GetRequiredService<IRepository<SyncEventOutbox, Guid>>()
            .InsertAsync(NewEvent(streamId, seq), autoSave: true));

    private async Task<SyncEventOutbox> ReadAsync(string streamId, long seq)
    {
        SyncEventOutbox result = null!;
        using (GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>())
        {
            await WithUnitOfWorkAsync(async () =>
                result = await GetRequiredService<IRepository<SyncEventOutbox, Guid>>()
                    .SingleAsync(x => x.StreamId == streamId && x.StreamSeq == seq));
        }

        return result;
    }
}
