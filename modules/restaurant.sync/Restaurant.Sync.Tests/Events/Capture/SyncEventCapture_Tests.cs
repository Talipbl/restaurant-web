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
using System.Reflection;
using Restaurant.Devices.Entities;
using Restaurant.Devices.Services;
using Restaurant.Inventory;
using Restaurant.Inventory.Dtos.StockCountDtos;
using Restaurant.Inventory.Dtos.StockTransactionDtos;
using Restaurant.Inventory.Entities;
using Restaurant.Inventory.Services;
using Restaurant.Order;
using Restaurant.Order.Dtos;
using Restaurant.Order.Entities;
using Restaurant.Order.Services;
using Restaurant.Products.Entities;
using Restaurant.Products.Enums;
using Restaurant.Shared.Authority;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Entities;
using Restaurant.Shared.Enums;
using Restaurant.Sync.Tests.Outbox;
using Volo.Abp;
using Volo.Abp.Identity;
using Volo.Abp.Timing;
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

    /* Spec 0011 AC-8 */

    [Fact]
    public async Task Should_Write_Order_Event_When_Box_Has_No_Event_Pipeline_Setting()
    {
        GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["BranchBox:EventSync:Enabled"].ShouldBeNull();
        typeof(SyncEventSyncOptions).GetProperty("Enabled").ShouldBeNull();

        var orderId = await CreateOrderAsync();

        (await EventsAsync(OrderStream(orderId))).Count.ShouldBe(1);
    }

    /* ========================================
     * KUTUDA SİPARİŞ İŞLEMLERİ: HANGİ YOL
     * ======================================== */

    /* AC-1 */

    [Fact]
    public async Task Should_Not_Record_Commands_When_All_Order_Operations_Run_On_Box()
    {
        var shop = await ArrangeShopAsync();
        var orders = GetRequiredService<IOrderAppService>();
        OrderDto order = null!;

        await OnShopAsync(shop, async () => order = await orders.CreateAsync(new CreateOrderDto { ServiceType = 2, SalesChannel = 1 }));
        await OnShopAsync(shop, async () => order = await orders.UpdateServiceContextAsync(order.Id,
            new UpdateOrderServiceContextDto { ServiceType = 2 }));
        for (var i = 0; i < 6; i++)
        {
            await OnShopAsync(shop, async () => order = await orders.AddLineAsync(order.Id,
                new AddOrderLineDto { ProductVariantId = shop.VariantId, Quantity = 1m }));
        }

        var lines = order.Lines.OrderBy(x => x.Id).Select(x => x.Id).ToList();
        await OnShopAsync(shop, async () => order = await orders.RemoveLineAsync(order.Id, lines[5]));
        await OnShopAsync(shop, async () => order = await orders.FireLinesAsync(order.Id,
            new OrderLineIdsDto { LineIds = { lines[0], lines[1], lines[2] } }));
        await OnShopAsync(shop, async () => order = await orders.StartPreparingLinesAsync(order.Id, new OrderLineIdsDto { LineIds = { lines[0] } }));
        await OnShopAsync(shop, async () => order = await orders.MarkLinesReadyAsync(order.Id, new OrderLineIdsDto { LineIds = { lines[0] } }));
        await OnShopAsync(shop, async () => order = await orders.MarkLinesDeliveredAsync(order.Id, new OrderLineIdsDto { LineIds = { lines[0] } }));
        await OnShopAsync(shop, async () => order = await orders.DeliverLinesDirectlyAsync(order.Id, new OrderLineIdsDto { LineIds = { lines[3] } }));
        await OnShopAsync(shop, async () => order = await orders.VoidLineAsync(order.Id, lines[4]));
        await OnShopAsync(shop, async () => order = await orders.CompLineAsync(order.Id, lines[1]));
        await OnShopAsync(shop, async () => order = await orders.WasteLineAsync(order.Id, lines[2],
            new WasteOrderLineDto { Reason = WasteReason.CookingError }));
        await OnShopAsync(shop, async () => order = await orders.ApplyDiscountAsync(order.Id, new ApplyDiscountDto { Amount = 1m }));
        await OnShopAsync(shop, async () => order = await orders.AddPaymentAsync(order.Id,
            new AddPaymentDto { PaymentType = PaymentType.Card, Amount = order.TotalAmount }));
        await OnShopAsync(shop, async () => order = await orders.CloseAsync(order.Id));

        OrderDto cancelled = null!;
        await OnShopAsync(shop, async () => cancelled = await orders.CreateAsync(new CreateOrderDto { ServiceType = 2, SalesChannel = 1 }));
        await OnShopAsync(shop, async () => cancelled = await orders.CancelAsync(cancelled.Id, new CancelOrderDto()));

        (await CommandsAsync(shop)).ShouldBeEmpty();
        (await EventsOfAsync(shop, SyncEventTypes.Order)).Select(x => x.StreamId).Distinct().Count().ShouldBe(2);
    }

    [Fact]
    public void Should_Leave_No_Command_Mark_On_Order_Service_Operations()
    {
        typeof(OrderAppService).GetMethods()
            .Where(x => x.GetCustomAttribute<SyncCommandAttribute>(inherit: true) != null)
            .Select(x => x.Name)
            .ShouldBeEmpty();
        typeof(OrderAppService).GetMethods()
            .Count(x => x.GetCustomAttribute<BranchOperationAttribute>(inherit: true) != null)
            .ShouldBe(16);
    }

    /* AC-1b */

    [Fact]
    public async Task Should_Take_Order_And_Payment_Times_From_Box_Clock_When_It_Differs_From_Abp_Clock()
    {
        var shop = await ArrangeShopAsync();
        var orders = GetRequiredService<IOrderAppService>();
        var boxClock = GetRequiredService<ShiftableBranchBoxClock>();
        var abpNow = GetRequiredService<IClock>().Now;
        OrderDto order = null!;

        boxClock.Shift(TimeSpan.FromHours(3));
        try
        {
            await OnShopAsync(shop, async () => order = await orders.CreateAsync(new CreateOrderDto { ServiceType = 2, SalesChannel = 1 }));
            await OnShopAsync(shop, async () => order = await orders.AddLineAsync(order.Id,
                new AddOrderLineDto { ProductVariantId = shop.VariantId, Quantity = 1m }));
            await OnShopAsync(shop, async () => order = await orders.AddPaymentAsync(order.Id,
                new AddPaymentDto { PaymentType = PaymentType.Card, Amount = order.TotalAmount }));
        }
        finally
        {
            boxClock.Shift(TimeSpan.Zero);
        }

        var (creationTime, paidAt) = await OrderTimesAsync(shop, order.Id);
        (creationTime - abpNow).ShouldBeGreaterThan(TimeSpan.FromHours(2.9));
        (paidAt - abpNow).ShouldBeGreaterThan(TimeSpan.FromHours(2.9));
    }

    /* AC-2 */

    [Fact]
    public async Task Should_Write_Order_Event_When_Order_Is_Opened_And_Line_Added_On_Box()
    {
        var shop = await ArrangeShopAsync();
        var order = await OpenWithLineAsync(shop);

        var events = await EventsOfAsync(shop, SyncEventTypes.Order);

        events.Select(x => x.StreamId).Distinct().ShouldBe(new[] { OrderStream(order.Id) });
        Body(events.Last()).Owned["Lines"].Count.ShouldBe(1);
    }

    /* AC-3 */

    [Fact]
    public async Task Should_Write_Payment_Event_When_Payment_Is_Taken_On_Box()
    {
        var shop = await ArrangeShopAsync();
        var order = await OpenWithLineAsync(shop);
        var orders = GetRequiredService<IOrderAppService>();

        await OnShopAsync(shop, async () => order = await orders.AddPaymentAsync(order.Id,
            new AddPaymentDto { PaymentType = PaymentType.Card, Amount = order.TotalAmount }));

        var payment = (await EventsOfAsync(shop, SyncEventTypes.Payment)).ShouldHaveSingleItem();
        Body(payment).Values["OrderId"].GetGuid().ShouldBe(order.Id);
    }

    /* AC-4 */

    [Fact]
    public async Task Should_Write_Event_For_Each_Sale_Consumption_When_Line_Is_Fired_On_Box()
    {
        var shop = await ArrangeShopAsync(withMenu: true);
        var order = await OpenWithLineAsync(shop, shop.MenuVariantId!.Value);

        await FireAsync(shop, order);

        var sales = await StockEventsAsync(shop, StockTransactionType.Sale);
        sales.Count.ShouldBe(2);
        sales.Select(x => x.Values["IngredientId"].GetGuid()).OrderBy(x => x)
            .ShouldBe(new[] { shop.CardId, shop.SecondCardId!.Value }.OrderBy(x => x));
    }

    /* AC-5a, AC-5b */

    [Fact]
    public async Task Should_Write_Reversal_And_Waste_Events_When_Consumed_Line_Is_Wasted_On_Box()
    {
        var shop = await ArrangeShopAsync();
        var order = await OpenWithLineAsync(shop);
        await FireAsync(shop, order);

        await OnShopAsync(shop, () => GetRequiredService<IOrderAppService>().WasteLineAsync(order.Id, order.Lines.Single().Id,
            new WasteOrderLineDto { Reason = WasteReason.CookingError }));

        var stock = await StockEventsAsync(shop);
        stock.Where(x => x.Values["Type"].GetInt32() == (int)StockTransactionType.Sale)
            .Select(x => x.Values["Quantity"].GetDecimal()).OrderBy(x => x).ShouldBe(new[] { -2m, 2m });
        stock.Where(x => x.Values["Type"].GetInt32() == (int)StockTransactionType.Waste)
            .Select(x => x.Values["Quantity"].GetDecimal()).ShouldBe(new[] { -2m });
    }

    /* AC-6 */

    [Fact]
    public async Task Should_Record_Command_And_Write_No_Event_When_Manual_Waste_Command_Runs_On_Box()
    {
        var shop = await ArrangeShopAsync();

        await OnShopAsync(shop, () => GetRequiredService<IStockTransactionAppService>().CreateAsync(new CreateStockTransactionDto
        {
            IngredientDefinitionId = shop.DefinitionId,
            Quantity = 1m,
            UnitCode = "kg",
            Type = (int)StockTransactionType.Waste,
            Notes = "Kırık şişe"
        }));

        (await CommandsAsync(shop)).Select(x => x.CommandName).ShouldBe(new[] { "CreateStockTransaction" });
        (await StockEventsAsync(shop)).ShouldBeEmpty();
        (await AllStockTransactionsAsync(shop)).ShouldContain(x => x.Type == StockTransactionType.Waste);
    }

    /* AC-6a */

    [Fact]
    public async Task Should_Write_Event_For_Expired_Batch_Waste_When_Sale_Consumes_Stock_On_Box()
    {
        var shop = await ArrangeShopAsync();
        // Son kullanma tarihi geçmiş parti, partili mal girişiyle oluşur.
        await OnShopAsync(shop, () => GetRequiredService<InventoryManager>().AddStockAsync(shop.CardId, 3m, "kg",
            StockTransactionType.Purchase, unitCost: 10m, batchNumber: "SKT-GECTI", expirationDate: DateTime.Now.AddDays(-2)));
        var order = await OpenWithLineAsync(shop);

        await FireAsync(shop, order);

        var waste = (await StockEventsAsync(shop, StockTransactionType.Waste)).ShouldHaveSingleItem();
        waste.Values["Quantity"].GetDecimal().ShouldBe(-3m);
        waste.Values["OrderLineId"].ValueKind.ShouldBe(JsonValueKind.Null);
        (await StockEventsAsync(shop, StockTransactionType.Sale)).Count.ShouldBe(1);
    }

    /* ========================================
     * KUTUDA KASA VE İŞ GÜNÜ: YENİ YOL
     * ======================================== */

    [Fact]
    public async Task Should_Not_Record_Commands_When_Cash_And_Business_Day_Operations_Run_On_Box()
    {
        var shop = await ArrangeShopAsync(withOpenDay: false);

        await RunCashDayAsync(shop);

        (await CommandsAsync(shop)).ShouldBeEmpty();
    }

    [Fact]
    public void Should_Leave_No_Command_Mark_On_Cash_And_Business_Day_Operations()
    {
        foreach (var type in new[] { typeof(CashSessionAppService), typeof(BusinessDayAppService) })
        {
            type.GetMethods()
                .Where(x => x.GetCustomAttribute<SyncCommandAttribute>(inherit: true) != null)
                .Select(x => x.Name)
                .ShouldBeEmpty();
        }

        typeof(CashSessionAppService).GetMethods()
            .Count(x => x.GetCustomAttribute<BranchOperationAttribute>(inherit: true) != null)
            .ShouldBe(3);
        typeof(BusinessDayAppService).GetMethods()
            .Count(x => x.GetCustomAttribute<BranchOperationAttribute>(inherit: true) != null)
            .ShouldBe(2);
    }

    [Fact]
    public async Task Should_Write_Cash_Session_Event_When_Cash_Session_Is_Opened_On_Box()
    {
        var shop = await ArrangeShopAsync();
        CashSessionDto session = null!;

        await OnShopAsync(shop, async () => session = await shop.Get<ICashSessionAppService>()
            .OpenAsync(new OpenCashSessionDto { OpeningFloat = 100m }));

        var events = await EventsOfAsync(shop, SyncEventTypes.CashSession);
        events.Select(x => x.StreamId).ShouldBe(new[] { $"{SyncEventTypes.CashSession}/{session.Id}" });
        Body(events.Single()).Values["Status"].GetInt32().ShouldBe((int)CashSessionStatus.Open);
    }

    [Fact]
    public async Task Should_Write_Cash_Movement_Event_When_Cash_Movement_Is_Added_On_Box()
    {
        var shop = await ArrangeShopAsync();
        var sessions = shop.Get<ICashSessionAppService>();
        CashSessionDto session = null!;
        CashMovementDto movement = null!;

        await OnShopAsync(shop, async () => session = await sessions.OpenAsync(new OpenCashSessionDto { OpeningFloat = 100m }));
        await OnShopAsync(shop, async () => movement = await sessions.AddMovementAsync(session.Id,
            new AddCashMovementDto { Type = (int)CashMovementType.CashTopUp, Amount = 25m, Description = "Bozuk para" }));

        var events = await EventsOfAsync(shop, SyncEventTypes.CashMovement);
        events.Select(x => x.StreamId).ShouldBe(new[] { $"{SyncEventTypes.CashMovement}/{movement.Id}" });
        Body(events.Single()).Values["CashSessionId"].GetGuid().ShouldBe(session.Id);
    }

    [Fact]
    public async Task Should_Write_Closed_Cash_Session_Event_When_Cash_Session_Is_Closed_On_Box()
    {
        var shop = await ArrangeShopAsync();
        var sessions = shop.Get<ICashSessionAppService>();
        CashSessionDto session = null!;

        await OnShopAsync(shop, async () => session = await sessions.OpenAsync(new OpenCashSessionDto { OpeningFloat = 100m }));
        await OnShopAsync(shop, () => sessions.CloseAsync(session.Id, new CloseCashSessionDto { CountedCash = 90m }));

        var events = await EventsOfAsync(shop, SyncEventTypes.CashSession);
        var last = Body(events.Last());
        last.Values["Status"].GetInt32().ShouldBe((int)CashSessionStatus.Closed);
        last.Values["Difference"].GetDecimal().ShouldBe(-10m);
        events.Select(x => x.WaitsForBranch).ShouldBe(new[] { false, true });
    }

    [Fact]
    public async Task Should_Write_Business_Day_Event_When_Business_Day_Is_Opened_On_Box()
    {
        var shop = await ArrangeShopAsync(withOpenDay: false);
        BusinessDayDto day = null!;

        await OnShopAsync(shop, async () => day = await shop.Get<IBusinessDayAppService>().OpenAsync());

        var events = await EventsOfAsync(shop, SyncEventTypes.BusinessDay);
        events.Select(x => x.StreamId).ShouldBe(new[] { $"{SyncEventTypes.BusinessDay}/{day.Id}" });
        Body(events.Single()).Values["Status"].GetInt32().ShouldBe((int)BusinessDayStatus.Open);
    }

    [Fact]
    public async Task Should_Write_Closed_Business_Day_Event_When_Business_Day_Is_Closed_On_Box()
    {
        var shop = await ArrangeShopAsync(withOpenDay: false);
        var days = shop.Get<IBusinessDayAppService>();

        await OnShopAsync(shop, () => days.OpenAsync());
        await OnShopAsync(shop, () => days.CloseAsync());

        var events = await EventsOfAsync(shop, SyncEventTypes.BusinessDay);
        Body(events.Last()).Values["Status"].GetInt32().ShouldBe((int)BusinessDayStatus.Closed);
        events.Select(x => x.WaitsForBranch).ShouldBe(new[] { false, true });
    }

    [Fact]
    public async Task Should_Write_No_Event_For_Day_End_Report_When_Business_Day_Is_Closed_On_Box()
    {
        var shop = await ArrangeShopAsync(withOpenDay: false);

        await RunCashDayAsync(shop);

        var reports = await shop.ReadAsync(() =>
            GetRequiredService<IRepository<DayEndReport, Guid>>().GetCountAsync());
        reports.ShouldBe(1);
        (await EventsOfAsync(shop)).Select(x => x.EventType).Distinct().OrderBy(x => x, StringComparer.Ordinal)
            .ShouldBe(new[] { SyncEventTypes.BusinessDay, SyncEventTypes.CashMovement, SyncEventTypes.CashSession });
    }

    [Fact]
    public async Task Should_Take_Cash_Session_Times_From_Box_Clock_When_It_Differs_From_Abp_Clock()
    {
        var shop = await ArrangeShopAsync();
        var sessions = shop.Get<ICashSessionAppService>();
        var boxClock = GetRequiredService<ShiftableBranchBoxClock>();
        var abpNow = GetRequiredService<IClock>().Now;
        CashSessionDto session = null!;

        boxClock.Shift(TimeSpan.FromHours(3));
        try
        {
            await OnShopAsync(shop, async () => session = await sessions.OpenAsync(new OpenCashSessionDto { OpeningFloat = 100m }));
            await OnShopAsync(shop, async () => session = await sessions.CloseAsync(session.Id, new CloseCashSessionDto { CountedCash = 100m }));
        }
        finally
        {
            boxClock.Shift(TimeSpan.Zero);
        }

        (session.OpenedAt - abpNow).ShouldBeGreaterThan(TimeSpan.FromHours(2.9));
        (session.ClosedAt!.Value - abpNow).ShouldBeGreaterThan(TimeSpan.FromHours(2.9));
    }

    /* Envanter belgeleri eski yolda kalır. */

    [Fact]
    public async Task Should_Record_Commands_And_Write_No_Event_When_Stock_Count_Is_Processed_On_Box()
    {
        var shop = await ArrangeShopAsync();
        var counts = GetRequiredService<IStockCountAppService>();
        StockCountDto count = null!;

        await OnShopAsync(shop, async () => count = await counts.CreateAsync(new CreateStockCountDto { IsFullCount = true }));
        await OnShopAsync(shop, () => counts.StartAsync(count.Id));

        (await CommandsAsync(shop)).Select(x => x.CommandName).ShouldBe(new[] { "CreateStockCount", "StartStockCount" });
        (await EventsOfAsync(shop)).ShouldBeEmpty();
    }

    /* Satışı kutu reddederse olay yazılmaz. */

    [Fact]
    public async Task Should_Write_No_Event_When_Box_Rejects_Firing_For_Insufficient_Stock()
    {
        var shop = await ArrangeShopAsync(stock: 1m);
        var order = await OpenWithLineAsync(shop);

        var exception = await Should.ThrowAsync<BusinessException>(() => FireAsync(shop, order));

        // Test host'u transaction açmadığı için siparişin kaydedilmiş olayı geri alınmaz; kutuda iş
        // birimi geri alınır. Burada yalnız stok tarafında olay olmadığı sınanır.
        exception.Code.ShouldBe("Inventory:BulkInsufficientStock");
        (await StockEventsAsync(shop)).ShouldBeEmpty();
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

    /* ---------- kutu dükkânı: gerçek uygulama servisleri ---------- */

    private Task<BoxShop> ArrangeShopAsync(bool withMenu = false, decimal stock = 10m, bool withOpenDay = true) =>
        BoxShop.ArrangeAsync(ServiceProvider, withMenu, stock, withOpenDay);

    private static Task<OrderDto> OpenWithLineAsync(BoxShop shop, Guid? variantId = null) => shop.OpenWithLineAsync(variantId);

    private static Task FireAsync(BoxShop shop, OrderDto order) =>
        shop.RunAsync(() => shop.Get<IOrderAppService>().FireLinesAsync(order.Id,
            new OrderLineIdsDto { LineIds = { order.Lines.Single().Id } }));

    private static Task OnShopAsync(BoxShop shop, Func<Task> action) => shop.RunAsync(action);

    /// <summary>Kutuda bir günün kasa akışı: gün açılır, kasa açılır, hareket eklenir, kasa ve gün kapanır.</summary>
    private static async Task RunCashDayAsync(BoxShop shop)
    {
        var days = shop.Get<IBusinessDayAppService>();
        var sessions = shop.Get<ICashSessionAppService>();
        CashSessionDto session = null!;

        await OnShopAsync(shop, () => days.OpenAsync());
        await OnShopAsync(shop, async () => session = await sessions.OpenAsync(new OpenCashSessionDto { OpeningFloat = 100m }));
        await OnShopAsync(shop, () => sessions.AddMovementAsync(session.Id,
            new AddCashMovementDto { Type = (int)CashMovementType.ExpensePayment, Amount = 10m, Description = "Tüp" }));
        await OnShopAsync(shop, () => sessions.CloseAsync(session.Id, new CloseCashSessionDto { CountedCash = 90m }));
        await OnShopAsync(shop, () => days.CloseAsync());
    }

    private static Task<List<SyncCommand>> CommandsAsync(BoxShop shop) => shop.ReadAsync(async () =>
        (await shop.Get<IRepository<SyncCommand, Guid>>().GetQueryableAsync())
            .Where(x => x.OrganizationUnitId == shop.BranchId).OrderBy(x => x.Seq).ToList());

    private Task<List<SyncEventOutbox>> EventsOfAsync(BoxShop shop, string? eventType = null) => shop.ReadAsync(async () =>
        (await GetRequiredService<IRepository<SyncEventOutbox, Guid>>().GetQueryableAsync())
            .Where(x => x.OrganizationUnitId == shop.BranchId && (eventType == null || x.EventType == eventType))
            .OrderBy(x => x.BranchSeq).ToList());

    private async Task<List<BootstrapRow>> StockEventsAsync(BoxShop shop, StockTransactionType? type = null) =>
        (await EventsOfAsync(shop, SyncEventTypes.StockTransaction)).Select(Body)
            .Where(x => type == null || x.Values["Type"].GetInt32() == (int)type).ToList();

    private Task<List<StockTransaction>> AllStockTransactionsAsync(BoxShop shop) => shop.ReadAsync(() =>
        GetRequiredService<IRepository<StockTransaction, Guid>>().GetListAsync(x => x.OrganizationUnitId == shop.BranchId));

    private static Task<(DateTime CreationTime, DateTime PaidAt)> OrderTimesAsync(BoxShop shop, Guid orderId) => shop.ReadAsync(async () =>
    {
        var order = await shop.Get<IRepository<OrderEntity, Guid>>().GetAsync(orderId);
        return (order.CreationTime, order.Payments.Single().PaidAt);
    });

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
