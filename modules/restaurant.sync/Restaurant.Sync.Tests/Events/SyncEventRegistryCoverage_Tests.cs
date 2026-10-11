using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Restaurant.Shared.Sync;
using Restaurant.Sync.Events;
using Shouldly;
using Xunit;

namespace Restaurant.Sync.Tests.Events;

/// <summary>
/// Kutunun komut yolunda yazdığı her aggregate'in yukarı akan listede bir olay tipi vardır. Liste
/// koddaki komut işaretlerinden okunur: yeni bir kutu işlemi eklendiğinde test kendiliğinden kapsar.
/// </summary>
public class SyncEventRegistryCoverage_Tests
{
    /// <summary>Komut işaretli kutu işlemlerini taşıyan uygulama katmanları.</summary>
    private static readonly Assembly[] CommandAssemblies =
    {
        typeof(Restaurant.Order.Services.OrderAppService).Assembly,
        typeof(Restaurant.Shared.Organizations.CashSessionAppService).Assembly,
        typeof(Restaurant.Inventory.Services.StockCountAppService).Assembly
    };

    private static IReadOnlyList<string> CommandAggregateTypes()
    {
        return CommandAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Select(method => method.GetCustomAttribute<SyncCommandAttribute>())
            .Where(attribute => attribute != null)
            .Select(attribute => attribute!.AggregateType)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /* AC-26 */

    [Fact]
    public void Every_box_written_aggregate_should_map_to_an_event_type_or_be_a_documented_exception()
    {
        var types = CommandAggregateTypes();

        // Tarama boş dönerse test hiçbir şey kanıtlamaz.
        types.ShouldContain("StockCount");
        types.ShouldContain("StockTransfer");
        // Sipariş, ödeme, kasa ve iş günü kutudan yalnız olayla gider; komut işaretleri yoktur.
        types.ShouldNotContain("Order");
        types.ShouldNotContain("CashSession");
        types.ShouldNotContain("BusinessDay");

        SyncEventCommandMap.FindUnmapped(types).ShouldBeEmpty(
            "Komut yolunda yazılan ama olay tipi olmayan aggregate var. SyncEventTypes'a ekleyin ya da " +
            "SyncEventCommandMap.Exceptions'a gerekçesiyle yazın.");
    }

    /* AC-27 */

    [Fact]
    public void An_unmapped_aggregate_type_should_be_reported_by_name()
    {
        var unmapped = SyncEventCommandMap.FindUnmapped(new[] { "Order", "LoyaltyCard" });

        unmapped.ShouldBe(new[] { "LoyaltyCard" });
    }

    /* AC-28 */

    [Fact]
    public void The_purchase_order_exception_should_carry_its_rationale_and_appear_in_the_scan()
    {
        CommandAggregateTypes().ShouldContain("PurchaseOrder");
        SyncEventCommandMap.Exceptions.Keys.ShouldBe(new[] { "PurchaseOrder" });
        SyncEventCommandMap.Exceptions["PurchaseOrder"].ShouldNotBeNullOrWhiteSpace();
        SyncEventCommandMap.FindEventType("PurchaseOrder").ShouldBeNull();
    }

    [Fact]
    public void The_stock_transaction_batch_command_should_map_to_the_stock_transaction_event()
    {
        SyncEventCommandMap.FindEventType("StockTransactionBatch").ShouldBe(SyncEventTypes.StockTransaction);
    }
}
