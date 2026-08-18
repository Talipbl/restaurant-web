using System;
using System.Linq;
using Restaurant.Order.Entities;
using Shouldly;
using Volo.Abp;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Tests.Entities;

/// <summary>
/// bkz. REST-181 - OrderLine.TaxRate'in satır oluşturulurken donduğunu ve TaxAmount'ın LineTotal
/// (brüt, indirim/terminal-durum sonrası) içinden doğru ayrıştırıldığını doğruluyor - DB
/// gerektirmiyor, Order_Discount_Tests.cs ile AYNI desen.
/// </summary>
public class Order_Tax_Tests
{
    private static OrderEntity CreateOrderWithLine(decimal unitPrice, decimal taxRate, decimal quantity = 1m)
    {
        var order = new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20260801-0001");
        order.AddLine(Guid.NewGuid(), quantity: quantity, unitPrice: unitPrice, taxRate: taxRate);
        return order;
    }

    [Fact]
    public void AddLine_Should_Freeze_TaxRate_On_The_Line()
    {
        var order = CreateOrderWithLine(unitPrice: 110m, taxRate: 10m);

        order.Lines.Single().TaxRate.ShouldBe(10m);
    }

    [Fact]
    public void TaxAmount_Should_Be_Extracted_From_Gross_LineTotal()
    {
        // 110 brüt, %10 KDV -> KDV payı = 110 * 10 / 110 = 10 (net 100 + KDV 10).
        var order = CreateOrderWithLine(unitPrice: 110m, taxRate: 10m);

        var line = order.Lines.Single();
        line.LineTotal.ShouldBe(110m);
        line.TaxAmount.ShouldBe(10m);
    }

    [Fact]
    public void TaxAmount_Should_Scale_With_Quantity()
    {
        // 200 brüt (100 * 2), %20 KDV -> KDV payı = 200 * 20 / 120 = 33.33 (2 ondalığa yuvarlı).
        var order = CreateOrderWithLine(unitPrice: 100m, taxRate: 20m, quantity: 2m);

        order.Lines.Single().TaxAmount.ShouldBe(33.33m);
    }

    [Fact]
    public void TaxAmount_Should_Be_Zero_When_TaxRate_Is_Zero()
    {
        var order = CreateOrderWithLine(unitPrice: 110m, taxRate: 0m);

        order.Lines.Single().TaxAmount.ShouldBe(0m);
    }

    [Fact]
    public void ApplyDiscount_Should_Shrink_TaxAmount_Proportionally()
    {
        // 110 brüt, %10 KDV -> indirim öncesi KDV payı 10. %10'luk (11) indirim sonrası
        // LineTotal 99'a düşer -> KDV payı da 99 * 10 / 110 = 9'a düşmeli.
        var order = CreateOrderWithLine(unitPrice: 110m, taxRate: 10m);

        order.ApplyDiscount(11m);

        var line = order.Lines.Single();
        line.LineTotal.ShouldBe(99m);
        line.TaxAmount.ShouldBe(9m);
    }

    [Fact]
    public void Comp_Should_Zero_Out_TaxAmount_Along_With_LineTotal()
    {
        var order = CreateOrderWithLine(unitPrice: 110m, taxRate: 10m);
        var line = order.Lines.Single();

        order.FireLines(new[] { line }, DateTime.Now);
        order.CompLine(line);

        line.LineTotal.ShouldBe(0m);
        line.TaxAmount.ShouldBe(0m);
        line.TaxRate.ShouldBe(10m); // oran kendisi donuk kalır, yalnızca tutar sıfırlanır
    }

    [Fact]
    public void Waste_Should_Zero_Out_TaxAmount_Along_With_LineTotal()
    {
        var order = CreateOrderWithLine(unitPrice: 110m, taxRate: 10m);
        var line = order.Lines.Single();

        order.FireLines(new[] { line }, DateTime.Now);
        order.WasteLine(line, WasteReason.Dropped, note: null);

        line.LineTotal.ShouldBe(0m);
        line.TaxAmount.ShouldBe(0m);
    }

    [Fact]
    public void Order_TotalTaxAmount_Should_Be_Sum_Of_Line_TaxAmounts()
    {
        var order = new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20260801-0001");
        order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 110m, taxRate: 10m); // TaxAmount 10
        order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 120m, taxRate: 20m); // TaxAmount 20

        order.TotalTaxAmount.ShouldBe(30m);
    }

    [Fact]
    public void AddLine_Should_Throw_When_TaxRate_Negative()
    {
        var order = new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20260801-0001");

        var exception = Assert.Throws<BusinessException>(() =>
            order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 10m, taxRate: -1m));

        exception.Code.ShouldBe(OrderErrorCodes.TaxRateOutOfRange);
    }

    [Fact]
    public void AddLine_Should_Throw_When_TaxRate_Above_100()
    {
        var order = new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20260801-0001");

        var exception = Assert.Throws<BusinessException>(() =>
            order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: 10m, taxRate: 100.01m));

        exception.Code.ShouldBe(OrderErrorCodes.TaxRateOutOfRange);
    }
}
