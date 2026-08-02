using Restaurant.Inventory.EventHandlers;
using Restaurant.Inventory.Entities;
using Restaurant.Order.Etos;
using Shouldly;
using System;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Inventory.Tests.EventHandlers;

/// <summary>
/// OrderCancelledEventHandler'ın idempotent olduğunu doğrular (bkz. OrderCompletedEventHandler_Tests
/// - aynı gerekçe). Gerçek "Return" stok hareketi REST-137'nin kapsamında.
/// </summary>
public class OrderCancelledEventHandler_Tests : InventoryIntegrationTestBase
{
    private readonly OrderCancelledEventHandler _handler;
    private readonly IRepository<ProcessedOrderEvent, Guid> _processedOrderEventRepository;

    public OrderCancelledEventHandler_Tests()
    {
        _handler = GetRequiredService<OrderCancelledEventHandler>();
        _processedOrderEventRepository = GetRequiredService<IRepository<ProcessedOrderEvent, Guid>>();
    }

    private static OrderCancelledEto CreateEventData(Guid orderId)
    {
        return new OrderCancelledEto
        {
            OrderId = orderId,
            OrganizationUnitId = Guid.NewGuid(),
            OrderNumber = "00001-20260801-0002",
            CancelledAt = DateTime.Now
        };
    }

    [Fact]
    public async Task HandleEventAsync_Should_Create_ProcessedOrderEvent_Record()
    {
        var orderId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _handler.HandleEventAsync(CreateEventData(orderId)));

        await WithUnitOfWorkAsync(async () =>
        {
            var count = await _processedOrderEventRepository.CountAsync(x =>
                x.OrderId == orderId && x.EventType == ProcessedOrderEventType.Cancelled);

            count.ShouldBe(1);
        });
    }

    [Fact]
    public async Task HandleEventAsync_Should_Not_Create_Second_Record_When_Event_Processed_Twice()
    {
        var orderId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _handler.HandleEventAsync(CreateEventData(orderId)));
        await WithUnitOfWorkAsync(() => _handler.HandleEventAsync(CreateEventData(orderId)));

        await WithUnitOfWorkAsync(async () =>
        {
            var count = await _processedOrderEventRepository.CountAsync(x =>
                x.OrderId == orderId && x.EventType == ProcessedOrderEventType.Cancelled);

            count.ShouldBe(1);
        });
    }

    /// <summary>
    /// Aynı sipariş için Completed ve Cancelled event türleri BAĞIMSIZ işlenmeli - unique index
    /// (OrderId, EventType) üzerinde olduğundan bu senaryo engellenmemeli.
    /// </summary>
    [Fact]
    public async Task Completed_And_Cancelled_Records_For_Same_Order_Should_Coexist()
    {
        var orderId = Guid.NewGuid();
        var completedHandler = GetRequiredService<OrderCompletedEventHandler>();

        await WithUnitOfWorkAsync(() => completedHandler.HandleEventAsync(new OrderCompletedEto
        {
            OrderId = orderId,
            OrganizationUnitId = Guid.NewGuid(),
            OrderNumber = "00001-20260801-0003",
            CompletedAt = DateTime.Now
        }));

        await WithUnitOfWorkAsync(() => _handler.HandleEventAsync(CreateEventData(orderId)));

        await WithUnitOfWorkAsync(async () =>
        {
            (await _processedOrderEventRepository.CountAsync(x => x.OrderId == orderId)).ShouldBe(2);
        });
    }
}
