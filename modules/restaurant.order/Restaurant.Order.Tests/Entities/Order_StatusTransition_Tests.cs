using System;
using Restaurant.Order.Entities;
using Shouldly;
using Volo.Abp;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Tests.Entities;

/// <summary>
/// Order durum geçişlerini (REST-98) doğruluyor. "Open" hiçbir zaman bir hedef durum olarak
/// AllowedTransitions tablosuna eklenmedi - yani "X -> Open" geçişini deneyecek bir public metod
/// yok (StartPreparing/MarkDelivered/Close/Cancel'ın hiçbiri Open'a gitmiyor). Bu, çalışma zamanı
/// kontrolünden daha güçlü bir garanti: derleme zamanında imkansız. Bu yüzden invalid-geçiş
/// matrisinde yalnızca public API üzerinden GERÇEKTEN denenebilecek hedefler (Preparing, Delivered,
/// Closed, Cancelled) yer alıyor.
/// </summary>
public class Order_StatusTransition_Tests
{
    private static OrderEntity CreateOrder()
    {
        return new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20260801-0001");
    }

    private static void AdvanceTo(OrderEntity order, OrderStatus status)
    {
        switch (status)
        {
            case OrderStatus.Open:
                break;
            case OrderStatus.Preparing:
                order.StartPreparing();
                break;
            case OrderStatus.Delivered:
                order.StartPreparing();
                order.MarkDelivered();
                break;
            case OrderStatus.Closed:
                order.StartPreparing();
                order.MarkDelivered();
                order.Close();
                break;
            case OrderStatus.Cancelled:
                order.Cancel();
                break;
        }
    }

    private static void InvokeTransition(OrderEntity order, OrderStatus target)
    {
        switch (target)
        {
            case OrderStatus.Preparing:
                order.StartPreparing();
                break;
            case OrderStatus.Delivered:
                order.MarkDelivered();
                break;
            case OrderStatus.Closed:
                order.Close();
                break;
            case OrderStatus.Cancelled:
                order.Cancel();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(target));
        }
    }

    [Fact]
    public void New_Order_Should_Start_As_Open()
    {
        var order = CreateOrder();

        order.Status.ShouldBe(OrderStatus.Open);
    }

    [Theory]
    [InlineData(OrderStatus.Open, OrderStatus.Preparing)]
    [InlineData(OrderStatus.Preparing, OrderStatus.Delivered)]
    [InlineData(OrderStatus.Delivered, OrderStatus.Closed)]
    [InlineData(OrderStatus.Open, OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Preparing, OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Delivered, OrderStatus.Cancelled)]
    public void Valid_Transitions_Should_Succeed(OrderStatus from, OrderStatus to)
    {
        var order = CreateOrder();
        AdvanceTo(order, from);

        InvokeTransition(order, to);

        order.Status.ShouldBe(to);
    }

    [Theory]
    [InlineData(OrderStatus.Open, OrderStatus.Delivered)]
    [InlineData(OrderStatus.Open, OrderStatus.Closed)]
    [InlineData(OrderStatus.Preparing, OrderStatus.Closed)]
    [InlineData(OrderStatus.Delivered, OrderStatus.Preparing)]
    [InlineData(OrderStatus.Closed, OrderStatus.Preparing)]
    [InlineData(OrderStatus.Closed, OrderStatus.Delivered)]
    [InlineData(OrderStatus.Closed, OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Cancelled, OrderStatus.Preparing)]
    [InlineData(OrderStatus.Cancelled, OrderStatus.Delivered)]
    [InlineData(OrderStatus.Cancelled, OrderStatus.Closed)]
    public void Invalid_Transitions_Should_Throw_And_Leave_Status_Unchanged(OrderStatus from, OrderStatus to)
    {
        var order = CreateOrder();
        AdvanceTo(order, from);

        var exception = Assert.Throws<BusinessException>(() => InvokeTransition(order, to));

        exception.Code.ShouldBe(OrderErrorCodes.InvalidStatusTransition);
        order.Status.ShouldBe(from);
    }

    [Fact]
    public void AddLine_Should_Throw_When_Order_Is_Closed()
    {
        var order = CreateOrder();
        AdvanceTo(order, OrderStatus.Closed);

        var exception = Assert.Throws<BusinessException>(() =>
            order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 10m));

        exception.Code.ShouldBe(OrderErrorCodes.OrderClosedOrCancelled);
    }

    [Fact]
    public void AddLine_Should_Throw_When_Order_Is_Cancelled()
    {
        var order = CreateOrder();
        AdvanceTo(order, OrderStatus.Cancelled);

        var exception = Assert.Throws<BusinessException>(() =>
            order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 10m));

        exception.Code.ShouldBe(OrderErrorCodes.OrderClosedOrCancelled);
    }

    [Fact]
    public void RemoveLine_And_Update_Methods_Should_Throw_When_Order_Is_Closed()
    {
        var order = CreateOrder();
        var line = order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 10m);
        order.AddPayment(PaymentType.Cash, 10m, DateTime.Now); // REST-101: Close() artık tam ödeme istiyor
        AdvanceTo(order, OrderStatus.Closed);

        Assert.Throws<BusinessException>(() => order.RemoveLine(line))
            .Code.ShouldBe(OrderErrorCodes.OrderClosedOrCancelled);

        Assert.Throws<BusinessException>(() => order.UpdateLineQuantity(line, 2))
            .Code.ShouldBe(OrderErrorCodes.OrderClosedOrCancelled);

        Assert.Throws<BusinessException>(() => order.UpdateLineUnitPrice(line, 20m))
            .Code.ShouldBe(OrderErrorCodes.OrderClosedOrCancelled);
    }

    /// <summary>
    /// REST-113: iptal, siparişin AÇIK OLDUĞU her aşamadan (Open/Preparing/Delivered) mümkün
    /// olmalı - kabul kriteri "yanlış sırayla ilerlemesini engellemek" diyor, iptali değil.
    /// </summary>
    [Theory]
    [InlineData(OrderStatus.Open)]
    [InlineData(OrderStatus.Preparing)]
    [InlineData(OrderStatus.Delivered)]
    public void Cancel_Should_Succeed_From_Any_Non_Terminal_Status(OrderStatus from)
    {
        var order = CreateOrder();
        AdvanceTo(order, from);

        order.Cancel();

        order.Status.ShouldBe(OrderStatus.Cancelled);
    }

    [Fact]
    public void Cancel_Should_Throw_When_Order_Already_Closed()
    {
        var order = CreateOrder();
        AdvanceTo(order, OrderStatus.Closed);

        var exception = Assert.Throws<BusinessException>(() => order.Cancel());

        exception.Code.ShouldBe(OrderErrorCodes.InvalidStatusTransition);
    }

    [Fact]
    public void Cancel_Should_Throw_When_Order_Already_Cancelled()
    {
        var order = CreateOrder();
        AdvanceTo(order, OrderStatus.Cancelled);

        var exception = Assert.Throws<BusinessException>(() => order.Cancel());

        exception.Code.ShouldBe(OrderErrorCodes.InvalidStatusTransition);
    }
}
