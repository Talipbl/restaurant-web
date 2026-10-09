using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Data;
using Restaurant.Shared.Organizations;
using Restaurant.Shared.Sync;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Entities;
using Restaurant.Sync.Events;
using Shouldly;
using Volo.Abp.Data;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Security.Claims;
using Volo.Abp.Uow;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Sync.Tests.Events.Capture;

/// <summary>
/// Kutuda yukarı akan aggregate'e yapılan her yazım, hangi yoldan gelirse gelsin, aynı kayıtta tek
/// bir olay üretir. Testler siparişi doğrudan repository ile yazar: yakalama uygulama servisi
/// metoduna bağlı değildir.
/// </summary>
public class SyncEventCapture_Tests : SyncIntegrationTestBase
{
    private static readonly Guid BranchId = SyncTestData.BranchId;

    public SyncEventCapture_Tests()
    {
        GetRequiredService<IOptions<SyncEventSyncOptions>>().Value.Enabled = true;
    }

    /* AC-1 */

    [Fact]
    public async Task Saving_a_new_order_should_write_one_event_for_it()
    {
        var orderId = await CreateOrderAsync();

        var events = await EventsAsync(OrderStream(orderId));

        events.Count.ShouldBe(1);
        events[0].EventType.ShouldBe(SyncEventTypes.Order);
        events[0].OrganizationUnitId.ShouldBe(BranchId);
        events[0].StreamSeq.ShouldBe(1);
    }

    /* AC-2 */

    [Fact]
    public async Task Changing_a_field_of_an_existing_order_should_write_an_event()
    {
        var orderId = await CreateOrderAsync();

        await OnBoxAsync(async repository =>
        {
            var order = await repository.GetAsync(orderId);
            order.SetOrderNumber("KUTU-DEGISTI");
        });

        var events = await EventsAsync(OrderStream(orderId));
        events.Count.ShouldBe(2);
        Body(events[1]).Values["OrderNumber"].GetString().ShouldBe("KUTU-DEGISTI");
    }

    /* AC-3 */

    [Fact]
    public async Task Changing_only_an_order_line_should_write_an_event_for_the_order()
    {
        var orderId = await CreateOrderAsync(withLine: true);

        await OnBoxAsync(async repository =>
        {
            var order = await repository.GetAsync(orderId);
            order.UpdateLineQuantity(order.Lines.Single(), 5m);
        });

        var events = await EventsAsync(OrderStream(orderId));
        events.Count.ShouldBe(2);
        Body(events[1]).Owned["Lines"].Single().Values["Quantity"].GetDecimal().ShouldBe(5m);
    }

    /* AC-4 */

    [Fact]
    public async Task Soft_deleting_an_order_should_write_an_event_carrying_the_deleted_state()
    {
        var orderId = await CreateOrderAsync();

        await OnBoxAsync(async repository => await repository.DeleteAsync(orderId));

        var events = await EventsAsync(OrderStream(orderId));
        events.Count.ShouldBe(2);
        Body(events[1]).Values["IsDeleted"].GetBoolean().ShouldBeTrue();
    }

    /* AC-5 */

    [Fact]
    public async Task Three_changes_to_the_same_order_in_one_save_should_write_one_event()
    {
        var orderId = await CreateOrderAsync(withLine: true);

        await OnBoxAsync(async repository =>
        {
            var order = await repository.GetAsync(orderId);
            order.SetOrderNumber("KUTU-ILK");
            order.UpdateLineQuantity(order.Lines.Single(), 3m);
            order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 7m, taxRate: 0);
        });

        var events = await EventsAsync(OrderStream(orderId));
        events.Count.ShouldBe(2);
        Body(events[1]).Owned["Lines"].Count.ShouldBe(2);
    }

    /* AC-7 */

    [Fact]
    public async Task The_body_should_carry_the_saved_state_and_null_fields_as_null()
    {
        var orderId = await CreateOrderAsync(withLine: true);

        var body = Body((await EventsAsync(OrderStream(orderId))).Single());

        body.Values["Id"].GetGuid().ShouldBe(orderId);
        body.Values.ShouldContainKey("ClosedAt");
        body.Values["ClosedAt"].ValueKind.ShouldBe(JsonValueKind.Null);
        body.Values["CreationTime"].GetDateTime().ShouldNotBe(default);
        body.Owned["Lines"].Single().Values["LineKey"].GetGuid().ShouldNotBe(Guid.Empty);
    }

    /* AC-8 */

    [Fact]
    public async Task Three_successive_events_of_a_stream_should_be_numbered_one_two_three()
    {
        var orderId = await CreateOrderAsync();
        await OnBoxAsync(async repository => (await repository.GetAsync(orderId)).SetOrderNumber("KUTU-A"));
        await OnBoxAsync(async repository => (await repository.GetAsync(orderId)).SetOrderNumber("KUTU-B"));

        (await EventsAsync(OrderStream(orderId))).Select(x => x.StreamSeq).ShouldBe(new long[] { 1, 2, 3 });
    }

    /* AC-9 */

    [Fact]
    public async Task Streams_of_two_aggregates_should_start_at_one_independently()
    {
        var first = await CreateOrderAsync();
        await OnBoxAsync(async repository => (await repository.GetAsync(first)).SetOrderNumber("KUTU-A"));
        var second = await CreateOrderAsync();

        (await EventsAsync(OrderStream(first))).Select(x => x.StreamSeq).ShouldBe(new long[] { 1, 2 });
        (await EventsAsync(OrderStream(second))).Select(x => x.StreamSeq).ShouldBe(new long[] { 1 });
    }

    /* AC-10 */

    [Fact]
    public async Task The_envelope_should_carry_the_acting_user_and_terminal()
    {
        var userId = Guid.NewGuid();
        var terminalId = Guid.NewGuid();

        var orderId = await CreateOrderAsync(userId: userId, terminalId: terminalId);

        var @event = (await EventsAsync(OrderStream(orderId))).Single();
        @event.ActorUserId.ShouldBe(userId);
        @event.TerminalId.ShouldBe(terminalId);
    }

    /* AC-11 */

    [Fact]
    public async Task An_operation_run_for_a_central_command_should_carry_its_id_as_causation()
    {
        var commandId = Guid.NewGuid();
        Guid orderId;

        using (BranchCommandExecutionContext.Change(commandId, aggregateId: null, DateTime.UtcNow))
        {
            orderId = await CreateOrderAsync();
        }

        (await EventsAsync(OrderStream(orderId))).Single().CausationId.ShouldBe(commandId);
    }

    /* AC-12a */

    [Fact]
    public async Task Writing_during_bootstrap_import_should_not_write_an_event()
    {
        Guid orderId;

        using (BootstrapImportScope.Begin())
        {
            orderId = await CreateOrderAsync();
        }

        (await EventsAsync(OrderStream(orderId))).ShouldBeEmpty();
    }

    /* AC-13 */

    [Fact]
    public async Task With_the_pipeline_disabled_saving_an_order_should_not_write_an_event()
    {
        GetRequiredService<IOptions<SyncEventSyncOptions>>().Value.Enabled = false;

        var orderId = await CreateOrderAsync();

        (await EventsAsync(OrderStream(orderId))).ShouldBeEmpty();
    }

    /* ========================================
     * YARDIMCILAR
     * ======================================== */

    private static string OrderStream(Guid orderId) => $"{SyncEventTypes.Order}/{orderId}";

    private static BootstrapRow Body(SyncEventOutbox @event) =>
        JsonSerializer.Deserialize<BootstrapRow>(@event.BodyJson, BootstrapJson.Options)!;

    private async Task<Guid> CreateOrderAsync(bool withLine = false, Guid? userId = null, Guid? terminalId = null)
    {
        var order = new OrderEntity(Guid.NewGuid(), BranchId, $"KUTU-{Guid.NewGuid():N}"[..20]);
        if (withLine)
        {
            order.AddLine(Guid.NewGuid(), quantity: 2, unitPrice: 10m, taxRate: 0);
        }

        await OnBoxAsync(repository => repository.InsertAsync(order), userId, terminalId);
        return order.Id;
    }

    /// <summary>Kutudaki gibi: şube bağlamı, kullanıcı ve terminal açık; iş birimi kaydedilir.</summary>
    private async Task OnBoxAsync(Func<IRepository<OrderEntity, Guid>, Task> action, Guid? userId = null, Guid? terminalId = null)
    {
        var current = GetRequiredService<ICurrentOrganizationUnit>();
        var previous = current.Id;
        current.Change(BranchId);
        try
        {
            using var actor = GetRequiredService<ICurrentPrincipalAccessor>().Change(new ClaimsPrincipal(
                new ClaimsIdentity(new[] { new Claim(AbpClaimTypes.UserId, (userId ?? Guid.NewGuid()).ToString()) }, "box-pin")));
            using var terminal = GetRequiredService<ICurrentTerminal>().Change(terminalId ?? Guid.NewGuid(), null);
            using var uow = GetRequiredService<IUnitOfWorkManager>().Begin(requiresNew: true, isTransactional: true);
            await action(GetRequiredService<IRepository<OrderEntity, Guid>>());
            await uow.CompleteAsync();
        }
        finally
        {
            current.Change(previous);
        }
    }

    private async Task<List<SyncEventOutbox>> EventsAsync(string streamId)
    {
        List<SyncEventOutbox> events = null!;
        using (GetRequiredService<IDataFilter>().Disable<IMultiOrganizationUnit>())
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var query = await GetRequiredService<IRepository<SyncEventOutbox, Guid>>().GetQueryableAsync();
                events = query.Where(x => x.StreamId == streamId).OrderBy(x => x.StreamSeq).ToList();
            });
        }

        return events;
    }
}
