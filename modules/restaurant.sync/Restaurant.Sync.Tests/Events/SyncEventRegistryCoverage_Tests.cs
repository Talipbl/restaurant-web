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
/// Kutunun yazdığı her yukarı akan aggregate olay olarak akar.
/// </summary>
public class SyncEventRegistryCoverage_Tests
{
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
