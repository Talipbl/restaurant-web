using System;
using Restaurant.Order.Entities;
using Shouldly;
using Volo.Abp;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Tests.Entities;

/// <summary>
/// Order/OrderLine saf domain mantığı - DB gerektirmiyor. TotalAmount'un private setter'ı
/// derleme zamanında dışarıdan set edilmeyi zaten engelliyor; burada doğrulanan, satırlardan
/// doğru hesaplanması.
/// </summary>
public class Order_Tests
{
    private static OrderEntity CreateOrder(Guid? organizationUnitId = null)
    {
        return new OrderEntity(Guid.NewGuid(), organizationUnitId ?? Guid.NewGuid(), "00001-20260801-0001");
    }

    [Fact]
    public void TotalAmount_Should_Be_Zero_For_New_Order()
    {
        var order = CreateOrder();

        order.TotalAmount.ShouldBe(0m);
        order.Lines.ShouldBeEmpty();
    }

    [Fact]
    public void AddLine_Should_Recalculate_TotalAmount()
    {
        var order = CreateOrder();

        order.AddLine(Guid.NewGuid(), quantity: 2, unitPrice: 10m, taxRate: 0);
        order.AddLine(Guid.NewGuid(), quantity: 3, unitPrice: 5m, taxRate: 0);

        order.TotalAmount.ShouldBe(35m); // (2*10) + (3*5)
        order.Lines.Count.ShouldBe(2);
    }

    [Fact]
    public void RemoveLine_Should_Recalculate_TotalAmount()
    {
        var order = CreateOrder();
        var line = order.AddLine(Guid.NewGuid(), quantity: 2, unitPrice: 10m, taxRate: 0);
        order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 15m, taxRate: 0);

        order.RemoveLine(line);

        order.TotalAmount.ShouldBe(15m);
        order.Lines.Count.ShouldBe(1);
    }

    [Fact]
    public void UpdateLineQuantity_Should_Recalculate_TotalAmount()
    {
        var order = CreateOrder();
        var line = order.AddLine(Guid.NewGuid(), quantity: 2, unitPrice: 10m, taxRate: 0);

        order.UpdateLineQuantity(line, 5);

        line.Quantity.ShouldBe(5m);
        line.LineTotal.ShouldBe(50m);
        order.TotalAmount.ShouldBe(50m);
    }

    [Fact]
    public void UpdateLineUnitPrice_Should_Recalculate_TotalAmount()
    {
        var order = CreateOrder();
        var line = order.AddLine(Guid.NewGuid(), quantity: 2, unitPrice: 10m, taxRate: 0);

        order.UpdateLineUnitPrice(line, 20m);

        line.UnitPrice.ShouldBe(20m);
        order.TotalAmount.ShouldBe(40m);
    }

    [Fact]
    public void AddLine_Should_Throw_When_Quantity_Not_Positive()
    {
        var order = CreateOrder();

        var exception = Assert.Throws<BusinessException>(() =>
            order.AddLine(Guid.NewGuid(), quantity: 0, unitPrice: 10m, taxRate: 0));

        exception.Code.ShouldBe(OrderErrorCodes.QuantityMustBePositive);
    }

    [Fact]
    public void AddLine_Should_Throw_When_UnitPrice_Negative()
    {
        var order = CreateOrder();

        var exception = Assert.Throws<BusinessException>(() =>
            order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: -1m, taxRate: 0));

        exception.Code.ShouldBe(OrderErrorCodes.UnitPriceCannotBeNegative);
    }

    [Fact]
    public void UpdateLineQuantity_Should_Throw_When_Line_Not_In_Order()
    {
        var order = CreateOrder();
        var otherOrder = CreateOrder();
        var foreignLine = otherOrder.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 10m, taxRate: 0);

        var exception = Assert.Throws<BusinessException>(() =>
            order.UpdateLineQuantity(foreignLine, 5));

        exception.Code.ShouldBe(OrderErrorCodes.OrderLineNotFound);
    }

    [Fact]
    public void SetOrderNumber_Should_Throw_When_Null_Or_Whitespace()
    {
        var order = CreateOrder();

        Assert.Throws<ArgumentException>(() => order.SetOrderNumber("  "));
    }
}
