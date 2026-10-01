using System;
using Restaurant.Order.Entities;
using Shouldly;
using Volo.Abp;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Tests.Entities;

/// <summary>
/// Order.AddPayment/Close'daki ödeme kurallarını (REST-101/124) doğruluyor - DB gerektirmiyor.
/// </summary>
public class Order_Payment_Tests
{
    private static OrderEntity CreateOrderWithLine(decimal unitPrice = 100m)
    {
        var order = new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20260801-0001");
        order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: unitPrice, taxRate: 0);
        return order;
    }

    private static void AdvanceAllLinesToDelivered(OrderEntity order)
    {
        var lines = new System.Collections.Generic.List<OrderLine>(order.Lines);
        order.FireLines(lines, DateTime.Now);
        foreach (var line in lines)
        {
            order.MarkLineReady(line);
            order.MarkLineDelivered(line);
        }
    }

    [Fact]
    public void AddPayment_Should_Record_Payment_And_Update_AmountPaid()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);

        var payment = order.AddPayment(PaymentType.Cash, 40m, tip: 5m, DateTime.Now);

        payment.Amount.ShouldBe(40m);
        payment.Tip.ShouldBe(5m);
        payment.Type.ShouldBe(PaymentType.Cash);
        order.CalculateAmountPaid().ShouldBe(40m);
        order.Payments.Count.ShouldBe(1);
    }

    [Fact]
    public void AddPayment_Should_Allow_Multiple_Partial_Payments_Of_Different_Types()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);

        order.AddPayment(PaymentType.Cash, 30m, tip: 0, DateTime.Now);
        order.AddPayment(PaymentType.Card, 70m, tip: 0, DateTime.Now);

        order.CalculateAmountPaid().ShouldBe(100m);
        order.Payments.Count.ShouldBe(2);
    }

    [Fact]
    public void AddPayment_Should_Throw_When_Single_Payment_Exceeds_Total()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);

        var exception = Assert.Throws<BusinessException>(() =>
            order.AddPayment(PaymentType.Cash, 150m, tip: 0, DateTime.Now));

        exception.Code.ShouldBe(OrderErrorCodes.PaymentExceedsOrderTotal);
        order.CalculateAmountPaid().ShouldBe(0m);
    }

    [Fact]
    public void AddPayment_Should_Throw_When_Cumulative_Payments_Exceed_Total()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);
        order.AddPayment(PaymentType.Cash, 60m, tip: 0, DateTime.Now);

        var exception = Assert.Throws<BusinessException>(() =>
            order.AddPayment(PaymentType.Card, 60m, tip: 0, DateTime.Now));

        exception.Code.ShouldBe(OrderErrorCodes.PaymentExceedsOrderTotal);
        order.CalculateAmountPaid().ShouldBe(60m);
    }

    [Fact]
    public void AddPayment_Should_Throw_When_Amount_Not_Positive()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);

        var exception = Assert.Throws<BusinessException>(() =>
            order.AddPayment(PaymentType.Cash, 0m, tip: 0, DateTime.Now));

        exception.Code.ShouldBe(OrderErrorCodes.PaymentAmountMustBePositive);
    }

    [Fact]
    public void AddPayment_Should_Throw_When_Tip_Is_Negative()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);

        var exception = Assert.Throws<BusinessException>(() =>
            order.AddPayment(PaymentType.Cash, 50m, tip: -1m, DateTime.Now));

        exception.Code.ShouldBe(OrderErrorCodes.TipCannotBeNegative);
    }

    [Fact]
    public void AddPayment_Should_Throw_When_Order_Is_Closed()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);
        order.AddPayment(PaymentType.Cash, 100m, tip: 0, DateTime.Now);
        AdvanceAllLinesToDelivered(order);
        order.Close();

        var exception = Assert.Throws<BusinessException>(() =>
            order.AddPayment(PaymentType.Cash, 1m, tip: 0, DateTime.Now));

        exception.Code.ShouldBe(OrderErrorCodes.OrderClosedOrCancelled);
    }

    [Fact]
    public void AddPayment_Should_Throw_When_Order_Is_Cancelled()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);
        order.Cancel(wasteReason: null, wasteReasonNote: null);

        var exception = Assert.Throws<BusinessException>(() =>
            order.AddPayment(PaymentType.Cash, 1m, tip: 0, DateTime.Now));

        exception.Code.ShouldBe(OrderErrorCodes.OrderClosedOrCancelled);
    }

    [Fact]
    public void Close_Should_Throw_When_Not_Fully_Paid()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);
        order.AddPayment(PaymentType.Cash, 60m, tip: 0, DateTime.Now);
        AdvanceAllLinesToDelivered(order);

        var exception = Assert.Throws<BusinessException>(() => order.Close());

        exception.Code.ShouldBe(OrderErrorCodes.OrderNotFullyPaid);
        order.Status.ShouldBe(OrderStatus.Open);
    }

    [Fact]
    public void Close_Should_Throw_When_No_Payment_At_All()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);
        AdvanceAllLinesToDelivered(order);

        var exception = Assert.Throws<BusinessException>(() => order.Close());

        exception.Code.ShouldBe(OrderErrorCodes.OrderNotFullyPaid);
    }

    [Fact]
    public void Close_Should_Succeed_When_Fully_Paid_With_Single_Payment()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);
        order.AddPayment(PaymentType.Card, 100m, tip: 10m, DateTime.Now);
        AdvanceAllLinesToDelivered(order);

        order.Close();

        order.Status.ShouldBe(OrderStatus.Closed);
    }

    [Fact]
    public void Close_Should_Succeed_When_Fully_Paid_With_Split_Payments()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);
        order.AddPayment(PaymentType.Cash, 40m, tip: 0, DateTime.Now);
        order.AddPayment(PaymentType.Card, 60m, tip: 0, DateTime.Now);
        AdvanceAllLinesToDelivered(order);

        order.Close();

        order.Status.ShouldBe(OrderStatus.Closed);
    }
}
