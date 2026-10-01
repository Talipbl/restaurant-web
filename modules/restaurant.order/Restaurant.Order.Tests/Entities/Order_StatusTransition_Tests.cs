using System;
using System.Collections.Generic;
using Restaurant.Order.Entities;
using Shouldly;
using Volo.Abp;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Tests.Entities;

/// <summary>
/// Order.Status'un satır bazlı yaşam döngüsünden (OrderLine.Status) ve ödeme durumundan nasıl
/// türetildiğini doğrular (bkz. REST-98). Order.Status artık elle set edilemez - yalnızca
/// Close()/Cancel() üzerinden, kendi iç koşulları sağlandığında değişir.
/// </summary>
public class Order_StatusTransition_Tests
{
    private static OrderEntity CreateOrder()
    {
        return new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20260801-0001");
    }

    private static OrderLine AddAndFireLine(OrderEntity order, decimal quantity = 1, decimal unitPrice = 10m)
    {
        var line = order.AddLine(Guid.NewGuid(), quantity, unitPrice, taxRate: 0);
        order.FireLines(new[] { line }, DateTime.Now);
        return line;
    }

    [Fact]
    public void New_Order_Should_Start_As_Open()
    {
        var order = CreateOrder();

        order.Status.ShouldBe(OrderStatus.Open);
    }

    [Fact]
    public void FireLines_Should_Throw_When_No_Lines_Selected()
    {
        var order = CreateOrder();

        var exception = Assert.Throws<BusinessException>(() =>
            order.FireLines(Array.Empty<OrderLine>(), DateTime.Now));

        exception.Code.ShouldBe(OrderErrorCodes.NoLinesSelected);
    }

    [Fact]
    public void FireLines_Should_Move_Line_To_InKitchen_And_Stamp_FiredAt()
    {
        var order = CreateOrder();
        var line = order.AddLine(Guid.NewGuid(), 1, 10m, taxRate: 0);
        var firedAt = DateTime.Now;

        order.FireLines(new[] { line }, firedAt);

        line.Status.ShouldBe(OrderLineStatus.InKitchen);
        line.FiredAt.ShouldBe(firedAt);
    }

    [Fact]
    public void FireLines_Should_Throw_When_Line_Already_Fired()
    {
        var order = CreateOrder();
        var line = AddAndFireLine(order);

        var exception = Assert.Throws<BusinessException>(() =>
            order.FireLines(new[] { line }, DateTime.Now));

        exception.Code.ShouldBe(OrderErrorCodes.InvalidLineStatusTransition);
    }

    [Fact]
    public void StartPreparingLines_Should_Stamp_Once_And_Keep_Line_InKitchen()
    {
        var order = CreateOrder();
        var line = AddAndFireLine(order);
        var firstStartedAt = DateTime.Now;

        order.StartPreparingLines(new[] { line }, firstStartedAt);
        order.StartPreparingLines(new[] { line }, firstStartedAt.AddMinutes(1));

        line.Status.ShouldBe(OrderLineStatus.InKitchen);
        line.PreparationStartedAt.ShouldBe(firstStartedAt);
    }

    [Fact]
    public void MarkLineReady_Then_MarkLineDelivered_Should_Advance_Status()
    {
        var order = CreateOrder();
        var line = AddAndFireLine(order);

        order.MarkLineReady(line);
        line.Status.ShouldBe(OrderLineStatus.Ready);

        order.MarkLineDelivered(line);
        line.Status.ShouldBe(OrderLineStatus.Delivered);
    }

    [Fact]
    public void DeliverLinesDirectly_Should_Move_Line_To_Delivered_And_Stamp_FiredAt()
    {
        var order = CreateOrder();
        var line = order.AddLine(Guid.NewGuid(), 1, 10m, taxRate: 0);
        var deliveredAt = DateTime.Now;

        order.DeliverLinesDirectly(new[] { line }, deliveredAt);

        line.Status.ShouldBe(OrderLineStatus.Delivered);
        line.FiredAt.ShouldBe(deliveredAt);
    }

    [Fact]
    public void DeliverLinesDirectly_Should_Throw_When_No_Lines_Selected()
    {
        var order = CreateOrder();

        var exception = Assert.Throws<BusinessException>(() =>
            order.DeliverLinesDirectly(Array.Empty<OrderLine>(), DateTime.Now));

        exception.Code.ShouldBe(OrderErrorCodes.NoLinesSelected);
    }

    [Fact]
    public void DeliverLinesDirectly_Should_Throw_When_Line_Already_Fired()
    {
        var order = CreateOrder();
        var line = AddAndFireLine(order);

        var exception = Assert.Throws<BusinessException>(() =>
            order.DeliverLinesDirectly(new[] { line }, DateTime.Now));

        exception.Code.ShouldBe(OrderErrorCodes.InvalidLineStatusTransition);
    }

    /// <summary>Doğrudan teslim edilen satır da mutfağa gönderilmiş satır gibi Zayi/İkram'a geçebilir - FiredAt ikisinde de doludur.</summary>
    [Fact]
    public void WasteLine_Should_Succeed_After_DeliverLinesDirectly()
    {
        var order = CreateOrder();
        var line = order.AddLine(Guid.NewGuid(), 1, 10m, taxRate: 0);
        order.DeliverLinesDirectly(new[] { line }, DateTime.Now);

        order.WasteLine(line, WasteReason.Dropped, note: null);

        line.Status.ShouldBe(OrderLineStatus.Waste);
    }

    [Fact]
    public void Close_Should_Succeed_When_Line_Delivered_Directly_And_Fully_Paid()
    {
        var order = CreateOrder();
        var line = order.AddLine(Guid.NewGuid(), 1, 10m, taxRate: 0);
        order.DeliverLinesDirectly(new[] { line }, DateTime.Now);
        order.AddPayment(PaymentType.Cash, 10m, tip: 0, DateTime.Now);

        order.Close();

        order.Status.ShouldBe(OrderStatus.Closed);
    }

    [Fact]
    public void VoidLine_Should_Succeed_Only_For_New_Line()
    {
        var order = CreateOrder();
        var line = order.AddLine(Guid.NewGuid(), 1, 10m, taxRate: 0);

        order.VoidLine(line);

        line.Status.ShouldBe(OrderLineStatus.Voided);
        line.LineTotal.ShouldBe(0);
    }

    [Fact]
    public void VoidLine_Should_Throw_When_Line_Already_Fired()
    {
        var order = CreateOrder();
        var line = AddAndFireLine(order);

        var exception = Assert.Throws<BusinessException>(() => order.VoidLine(line));

        exception.Code.ShouldBe(OrderErrorCodes.OnlyNewLineCanBeModified);
    }

    [Fact]
    public void CompLine_Should_Throw_When_Line_Not_Fired_Yet()
    {
        var order = CreateOrder();
        var line = order.AddLine(Guid.NewGuid(), 1, 10m, taxRate: 0);

        var exception = Assert.Throws<BusinessException>(() => order.CompLine(line));

        exception.Code.ShouldBe(OrderErrorCodes.LineNotFiredYet);
    }

    [Fact]
    public void CompLine_Should_Zero_Out_LineTotal()
    {
        var order = CreateOrder();
        var line = AddAndFireLine(order, quantity: 2, unitPrice: 10m);

        order.CompLine(line);

        line.Status.ShouldBe(OrderLineStatus.Comp);
        line.LineTotal.ShouldBe(0);
        order.TotalAmount.ShouldBe(0);
    }

    [Fact]
    public void WasteLine_Should_Require_Fired_Line_And_Zero_Out_LineTotal()
    {
        var order = CreateOrder();
        var line = AddAndFireLine(order, quantity: 2, unitPrice: 10m);

        order.WasteLine(line, WasteReason.Dropped, note: null);

        line.Status.ShouldBe(OrderLineStatus.Waste);
        line.LineTotal.ShouldBe(0);
        order.TotalAmount.ShouldBe(0);
    }

    /// <summary>
    /// REST-194: "sebep verilmeden işlem reddedilir." WasteReason C#'ta non-nullable enum
    /// olduğundan, istekte alan boş bırakılırsa (WasteReason)0 gibi TANIMSIZ bir değere düşebilir -
    /// yalnızca Other özel durumunu değil, geçersiz her enum değerini de reddetmek gerekiyor.
    /// </summary>
    [Fact]
    public void WasteLine_Should_Throw_When_Reason_Is_Undefined_Enum_Value()
    {
        var order = CreateOrder();
        var line = AddAndFireLine(order);

        var exception = Assert.Throws<BusinessException>(() =>
            order.WasteLine(line, (WasteReason)0, note: null));

        exception.Code.ShouldBe(OrderErrorCodes.InvalidWasteReason);
    }

    [Fact]
    public void AddLine_Should_Throw_When_Order_Is_Closed()
    {
        var order = CreateOrder();
        var line = AddAndFireLine(order, unitPrice: 10m);
        order.MarkLineReady(line);
        order.MarkLineDelivered(line);
        order.AddPayment(PaymentType.Cash, 10m, tip: 0, DateTime.Now);
        order.Close();

        var exception = Assert.Throws<BusinessException>(() =>
            order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 10m, taxRate: 0));

        exception.Code.ShouldBe(OrderErrorCodes.OrderClosedOrCancelled);
    }

    [Fact]
    public void AddLine_Should_Throw_When_Order_Is_Cancelled()
    {
        var order = CreateOrder();
        order.Cancel(wasteReason: null, wasteReasonNote: null);

        var exception = Assert.Throws<BusinessException>(() =>
            order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 10m, taxRate: 0));

        exception.Code.ShouldBe(OrderErrorCodes.OrderClosedOrCancelled);
    }

    [Fact]
    public void RemoveLine_And_Update_Methods_Should_Throw_For_Fired_Line()
    {
        var order = CreateOrder();
        var line = AddAndFireLine(order);

        Assert.Throws<BusinessException>(() => order.RemoveLine(line))
            .Code.ShouldBe(OrderErrorCodes.OnlyNewLineCanBeModified);

        Assert.Throws<BusinessException>(() => order.UpdateLineQuantity(line, 2))
            .Code.ShouldBe(OrderErrorCodes.OnlyNewLineCanBeModified);

        Assert.Throws<BusinessException>(() => order.UpdateLineUnitPrice(line, 20m))
            .Code.ShouldBe(OrderErrorCodes.OnlyNewLineCanBeModified);
    }

    [Fact]
    public void Close_Should_Throw_When_Lines_Not_All_Terminal()
    {
        var order = CreateOrder();
        AddAndFireLine(order); // InKitchen - henüz terminal değil

        var exception = Assert.Throws<BusinessException>(() => order.Close());

        exception.Code.ShouldBe(OrderErrorCodes.OrderFulfillmentNotComplete);
    }

    [Fact]
    public void Close_Should_Throw_When_Not_Fully_Paid()
    {
        var order = CreateOrder();
        var line = AddAndFireLine(order, unitPrice: 10m);
        order.MarkLineReady(line);
        order.MarkLineDelivered(line);

        var exception = Assert.Throws<BusinessException>(() => order.Close());

        exception.Code.ShouldBe(OrderErrorCodes.OrderNotFullyPaid);
    }

    [Fact]
    public void Close_Should_Succeed_When_All_Lines_Terminal_And_Fully_Paid()
    {
        var order = CreateOrder();
        var line = AddAndFireLine(order, unitPrice: 10m);
        order.MarkLineReady(line);
        order.MarkLineDelivered(line);
        order.AddPayment(PaymentType.Cash, 10m, tip: 0, DateTime.Now);

        order.Close();

        order.Status.ShouldBe(OrderStatus.Closed);
    }

    [Fact]
    public void Close_Should_Throw_When_Order_Already_Closed()
    {
        var order = CreateOrder();
        var line = AddAndFireLine(order, unitPrice: 10m);
        order.MarkLineReady(line);
        order.MarkLineDelivered(line);
        order.AddPayment(PaymentType.Cash, 10m, tip: 0, DateTime.Now);
        order.Close();

        var exception = Assert.Throws<BusinessException>(() => order.Close());

        exception.Code.ShouldBe(OrderErrorCodes.OrderClosedOrCancelled);
    }

    [Fact]
    public void Cancel_With_Only_New_Lines_Should_Void_Them_Without_Waste_Reason()
    {
        var order = CreateOrder();
        var line = order.AddLine(Guid.NewGuid(), 1, 10m, taxRate: 0);

        order.Cancel(wasteReason: null, wasteReasonNote: null);

        order.Status.ShouldBe(OrderStatus.Cancelled);
        line.Status.ShouldBe(OrderLineStatus.Voided);
    }

    [Fact]
    public void Cancel_With_Fired_Line_Should_Require_WasteReason()
    {
        var order = CreateOrder();
        AddAndFireLine(order);

        var exception = Assert.Throws<BusinessException>(() =>
            order.Cancel(wasteReason: null, wasteReasonNote: null));

        exception.Code.ShouldBe(OrderErrorCodes.WasteReasonRequired);
    }

    [Fact]
    public void Cancel_With_Fired_Line_Should_Convert_It_To_Waste()
    {
        var order = CreateOrder();
        var line = AddAndFireLine(order);

        order.Cancel(WasteReason.Dropped, "test");

        order.Status.ShouldBe(OrderStatus.Cancelled);
        line.Status.ShouldBe(OrderLineStatus.Waste);
        line.WasteReason.ShouldBe(WasteReason.Dropped);
    }

    [Fact]
    public void Cancel_Should_Throw_When_Order_Already_Closed()
    {
        var order = CreateOrder();
        var line = AddAndFireLine(order, unitPrice: 10m);
        order.MarkLineReady(line);
        order.MarkLineDelivered(line);
        order.AddPayment(PaymentType.Cash, 10m, tip: 0, DateTime.Now);
        order.Close();

        var exception = Assert.Throws<BusinessException>(() =>
            order.Cancel(wasteReason: null, wasteReasonNote: null));

        exception.Code.ShouldBe(OrderErrorCodes.OrderClosedOrCancelled);
    }

    [Fact]
    public void Cancel_Should_Throw_When_Order_Already_Cancelled()
    {
        var order = CreateOrder();
        order.Cancel(wasteReason: null, wasteReasonNote: null);

        var exception = Assert.Throws<BusinessException>(() =>
            order.Cancel(wasteReason: null, wasteReasonNote: null));

        exception.Code.ShouldBe(OrderErrorCodes.OrderClosedOrCancelled);
    }
}
