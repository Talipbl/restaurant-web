using System;
using System.Linq;
using Restaurant.Order.Entities;
using Shouldly;
using Volo.Abp;
using Xunit;
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Order.Tests.Entities;

/// <summary>
/// bkz. REST-204 - Order.ApplyDiscount'un pro-rata dağıtımını, yuvarlama artığı kuralını,
/// TotalAmount değişmezini, Comp/Waste/Void sonrası DiscountAmount'ın korunduğunu ve ödeme
/// başladıktan sonra kilitlendiğini doğruluyor - DB gerektirmiyor (bkz. Order_Payment_Tests.cs
/// ile aynı desen).
/// </summary>
public class Order_Discount_Tests
{
    private static OrderEntity CreateOrderWithLine(decimal unitPrice = 100m, decimal quantity = 1m)
    {
        var order = new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20260801-0001");
        order.AddLine(Guid.NewGuid(), quantity: quantity, unitPrice: unitPrice, taxRate: 0);
        return order;
    }

    private static OrderEntity CreateOrderWithLines(params decimal[] unitPrices)
    {
        var order = new OrderEntity(Guid.NewGuid(), Guid.NewGuid(), "00001-20260801-0001");
        foreach (var unitPrice in unitPrices)
        {
            order.AddLine(Guid.NewGuid(), quantity: 1, unitPrice: unitPrice, taxRate: 0);
        }
        return order;
    }

    [Fact]
    public void ApplyDiscount_Should_Distribute_Full_Amount_To_Single_Line()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);

        order.ApplyDiscount(20m);

        var line = order.Lines.Single();
        line.DiscountAmount.ShouldBe(20m);
        line.LineTotal.ShouldBe(80m);
        order.TotalAmount.ShouldBe(80m);
    }

    [Fact]
    public void ApplyDiscount_Should_Distribute_Proportionally_Across_Multiple_Lines()
    {
        // Toplam brüt 100 (60 + 40); 10 indirim, satırların brüt oranına göre (%60/%40) dağıtılmalı.
        var order = CreateOrderWithLines(60m, 40m);

        order.ApplyDiscount(10m);

        var lines = order.Lines.ToList();
        lines[0].DiscountAmount.ShouldBe(6m);
        lines[1].DiscountAmount.ShouldBe(4m);
        order.TotalAmount.ShouldBe(90m);
    }

    /// <summary>
    /// Toplam sapma testi: satır sayısı arttıkça kuruşa yuvarlama tek tek satırlarda küçük
    /// farklar yaratabilir (200/300*10 = 6.6666... -> 6.67, vb.) ama Sum(DiscountAmount) HER ZAMAN
    /// istenen toplam indirime tam eşit olmalı - kayıp/fazlalık en büyük brüt tutarlı satıra
    /// (burada 200 birimlik ilk satır) yazılarak giderilir.
    /// </summary>
    [Fact]
    public void ApplyDiscount_Should_Assign_Rounding_Remainder_To_Largest_Line_With_No_Total_Deviation()
    {
        var order = CreateOrderWithLines(200m, 50m, 50m);

        order.ApplyDiscount(10m);

        var lines = order.Lines.ToList();
        lines[0].DiscountAmount.ShouldBe(6.66m); // 6.67 - 0.01 yuvarlama düzeltmesi
        lines[1].DiscountAmount.ShouldBe(1.67m);
        lines[2].DiscountAmount.ShouldBe(1.67m);

        lines.Sum(l => l.DiscountAmount).ShouldBe(10m); // sapma yok
        order.TotalAmount.ShouldBe(290m);
    }

    [Fact]
    public void ApplyDiscount_Should_Preserve_TotalAmount_Equals_Sum_Of_LineTotals_Invariant()
    {
        var order = CreateOrderWithLines(33.33m, 33.33m, 33.34m);

        order.ApplyDiscount(15m);

        order.TotalAmount.ShouldBe(order.Lines.Sum(l => l.LineTotal));
    }

    [Fact]
    public void ApplyDiscount_Should_Not_Clear_DiscountAmount_When_Line_Later_Becomes_Comp()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);
        order.ApplyDiscount(20m);
        var line = order.Lines.Single();

        order.FireLines(new[] { line }, DateTime.Now);
        order.CompLine(line);

        line.Status.ShouldBe(OrderLineStatus.Comp);
        line.LineTotal.ShouldBe(0m); // ciro sıfırlandı
        line.DiscountAmount.ShouldBe(20m); // ama "ne kadar indirim verdik" kaybolmadı
        order.TotalAmount.ShouldBe(0m);
    }

    [Fact]
    public void ApplyDiscount_Should_Not_Clear_DiscountAmount_When_Line_Later_Becomes_Waste()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);
        order.ApplyDiscount(15m);
        var line = order.Lines.Single();

        order.FireLines(new[] { line }, DateTime.Now);
        order.WasteLine(line, WasteReason.Dropped, note: null);

        line.LineTotal.ShouldBe(0m);
        line.DiscountAmount.ShouldBe(15m);
    }

    [Fact]
    public void ApplyDiscount_Should_Exclude_Already_Terminal_Lines_From_Distribution()
    {
        var order = CreateOrderWithLines(50m, 50m);
        var lines = order.Lines.ToList();
        order.VoidLine(lines[0]); // Yeni -> İptal, mutfağa gitmeden

        order.ApplyDiscount(10m);

        lines[0].DiscountAmount.ShouldBe(0m); // terminal satır dağıtıma hiç dahil olmadı
        lines[1].DiscountAmount.ShouldBe(10m); // tüm indirim tek kalan uygun satıra gitti
    }

    [Fact]
    public void ApplyDiscount_Should_Throw_When_Amount_Is_Negative()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);

        var exception = Assert.Throws<BusinessException>(() => order.ApplyDiscount(-1m));

        exception.Code.ShouldBe(OrderErrorCodes.DiscountAmountCannotBeNegative);
    }

    [Fact]
    public void ApplyDiscount_Should_Throw_When_Amount_Exceeds_Order_Gross_Total()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);

        var exception = Assert.Throws<BusinessException>(() => order.ApplyDiscount(100.01m));

        exception.Code.ShouldBe(OrderErrorCodes.DiscountExceedsOrderTotal);
    }

    [Fact]
    public void ApplyDiscount_Should_Throw_When_Payment_Already_Received()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);
        order.AddPayment(PaymentType.Cash, 30m, tip: 0, DateTime.Now);

        var exception = Assert.Throws<BusinessException>(() => order.ApplyDiscount(10m));

        exception.Code.ShouldBe(OrderErrorCodes.DiscountCannotBeChangedAfterPayment);
    }

    [Fact]
    public void ApplyDiscount_Should_Be_Idempotent_And_Replace_Previous_Distribution()
    {
        var order = CreateOrderWithLines(60m, 40m);

        order.ApplyDiscount(10m);
        order.ApplyDiscount(20m); // aynı sipariş üzerinde YENİDEN hesaplama (kampanya motoru böyle çağırır)

        var lines = order.Lines.ToList();
        lines[0].DiscountAmount.ShouldBe(12m); // 60/100 * 20
        lines[1].DiscountAmount.ShouldBe(8m);  // 40/100 * 20
        order.TotalAmount.ShouldBe(80m);
    }

    [Fact]
    public void ApplyDiscount_Zero_Should_Clear_Any_Existing_Discount()
    {
        var order = CreateOrderWithLine(unitPrice: 100m);
        order.ApplyDiscount(20m);

        order.ApplyDiscount(0m);

        order.Lines.Single().DiscountAmount.ShouldBe(0m);
        order.TotalAmount.ShouldBe(100m);
    }
}
