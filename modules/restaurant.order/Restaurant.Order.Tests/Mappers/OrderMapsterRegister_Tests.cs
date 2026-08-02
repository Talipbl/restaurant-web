using System;
using Mapster;
using Restaurant.Order.DTOs;
using Restaurant.Order.Mappers;
using Shouldly;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Tests.Mappers;

/// <summary>
/// OrderAppService artık DTO'ları elle değil ObjectMapper/Mapster üzerinden üretiyor
/// (bkz. OrderMapsterRegister). Burada asıl risk taşıyan iki nokta doğrulanıyor: enum Status'un
/// int'e dönüşümü ve Lines koleksiyonundaki nullable UnitCost'un (0 ile karışmadan) doğru
/// taşınması - ikisi de convention-based eşlemeye bırakılmayıp derleme zamanında değil çalışma
/// zamanında test edilmesi gereken noktalar.
/// </summary>
public class OrderMapsterRegister_Tests
{
    private static TypeAdapterConfig CreateConfig()
    {
        var config = new TypeAdapterConfig();
        new OrderMapsterRegister().Register(config);
        return config;
    }

    [Fact]
    public void Should_Map_Order_To_OrderDto()
    {
        var order = new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20260801-0001");
        order.AddLine(Guid.NewGuid(), quantity: 2, unitPrice: 10m, unitCost: 6m);
        order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 15m); // unitCost yok -> null kalmalı
        order.StartPreparing();

        var dto = order.Adapt<OrderDto>(CreateConfig());

        dto.Id.ShouldBe(order.Id);
        dto.OrderNumber.ShouldBe(order.OrderNumber);
        dto.TotalAmount.ShouldBe(order.TotalAmount);
        dto.OrganizationUnitId.ShouldBe(order.OrganizationUnitId);
        dto.Status.ShouldBe((int)OrderStatus.Preparing);
        dto.ServiceType.ShouldBe((int)ServiceType.Takeaway);
        dto.TableId.ShouldBeNull();

        dto.Lines.Count.ShouldBe(2);

        var firstLine = dto.Lines.Find(l => l.UnitCost != null);
        firstLine.ShouldNotBeNull();
        firstLine!.UnitCost.ShouldBe(6m);
        firstLine.Quantity.ShouldBe(2m);
        firstLine.UnitPrice.ShouldBe(10m);
        firstLine.LineTotal.ShouldBe(20m);

        var secondLine = dto.Lines.Find(l => l.UnitCost == null);
        secondLine.ShouldNotBeNull();
        secondLine!.LineTotal.ShouldBe(15m);
    }
}
