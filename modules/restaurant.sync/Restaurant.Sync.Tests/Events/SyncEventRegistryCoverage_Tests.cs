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
/// Kutu buluta komut yazmaz; yazdığı her aggregate olay olarak akar. Komut işaretleri koddan okunur:
/// yeni bir kutu işlemine komut işareti eklenirse test kendiliğinden yakalar.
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

    [Fact]
    public void Should_Find_No_Command_Mark_On_Box_Operations()
    {
        // Kutunun yazdığı her aggregate olay olarak akar. Yeni bir komut işareti eklenirse aggregate'i
        // SyncEventTypes'a eklenmeli ve işaret kaldırılmalıdır; yoksa bulut onu reddeder.
        CommandAggregateTypes().ShouldBeEmpty();
    }

    [Fact]
    public void Should_Capture_Every_Upstream_Aggregate_On_Box()
    {
        SyncEventTypes.Aggregates.Keys.OrderBy(x => x, StringComparer.Ordinal)
            .ShouldBe(SyncEventTypes.Live.OrderBy(x => x, StringComparer.Ordinal));
    }

    /* AC-27 */

    [Fact]
    public void An_unmapped_aggregate_type_should_be_reported_by_name()
    {
        var unmapped = SyncEventCommandMap.FindUnmapped(new[] { "Order", "LoyaltyCard" });

        unmapped.ShouldBe(new[] { "LoyaltyCard" });
    }

    [Fact]
    public void Should_Map_Purchase_Order_To_Its_Own_Event_Type_Without_Exception()
    {
        SyncEventCommandMap.Exceptions.ShouldBeEmpty();
        SyncEventCommandMap.FindEventType("PurchaseOrder").ShouldBe(SyncEventTypes.PurchaseOrder);
    }

    [Fact]
    public void The_stock_transaction_batch_command_should_map_to_the_stock_transaction_event()
    {
        SyncEventCommandMap.FindEventType("StockTransactionBatch").ShouldBe(SyncEventTypes.StockTransaction);
    }
}
