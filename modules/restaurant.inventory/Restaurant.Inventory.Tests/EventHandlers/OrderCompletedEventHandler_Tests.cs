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
/// OrderCompletedEventHandler'ın idempotent olduğunu doğrular: aynı sipariş için event iki kez
/// işlense bile ProcessedOrderEvent kaydı yalnızca bir kez oluşturuluyor (bkz. REST-103/132).
/// </summary>
public class OrderCompletedEventHandler_Tests : InventoryIntegrationTestBase
{
    private readonly OrderCompletedEventHandler _handler;
    private readonly IRepository<ProcessedOrderEvent, Guid> _processedOrderEventRepository;

    public OrderCompletedEventHandler_Tests()
    {
        _handler = GetRequiredService<OrderCompletedEventHandler>();
        _processedOrderEventRepository = GetRequiredService<IRepository<ProcessedOrderEvent, Guid>>();
    }

    private static OrderCompletedEto CreateEventData(Guid orderId)
    {
        return new OrderCompletedEto
        {
            OrderId = orderId,
            OrganizationUnitId = Guid.NewGuid(),
            OrderNumber = "00001-20260801-0001",
            CompletedAt = DateTime.Now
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
                x.OrderId == orderId && x.EventType == ProcessedOrderEventType.Completed);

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
                x.OrderId == orderId && x.EventType == ProcessedOrderEventType.Completed);

            count.ShouldBe(1);
        });
    }

    /// <summary>Farklı sipariş id'leri için ayrı kayıt oluşmalı - idempotency kontrolü OrderId'ye özgü.</summary>
    [Fact]
    public async Task HandleEventAsync_Should_Create_Separate_Records_For_Different_Orders()
    {
        var firstOrderId = Guid.NewGuid();
        var secondOrderId = Guid.NewGuid();

        await WithUnitOfWorkAsync(() => _handler.HandleEventAsync(CreateEventData(firstOrderId)));
        await WithUnitOfWorkAsync(() => _handler.HandleEventAsync(CreateEventData(secondOrderId)));

        await WithUnitOfWorkAsync(async () =>
        {
            (await _processedOrderEventRepository.CountAsync(x => x.OrderId == firstOrderId)).ShouldBe(1);
            (await _processedOrderEventRepository.CountAsync(x => x.OrderId == secondOrderId)).ShouldBe(1);
        });
    }
}
