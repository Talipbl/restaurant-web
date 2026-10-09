using System;
using System.Collections.Generic;
using CashSession = Restaurant.Shared.Entities.CashSession;
using BusinessDay = Restaurant.Shared.Entities.BusinessDay;
using GoodsReceipt = Restaurant.Inventory.Entities.GoodsReceipt;
using OrderAggregate = Restaurant.Order.Entities.Order;
using PaymentEntity = Restaurant.Order.Entities.Payment;
using ProductionOrder = Restaurant.Inventory.Entities.ProductionOrder;
using StockCount = Restaurant.Inventory.Entities.StockCount;
using StockTransaction = Restaurant.Inventory.Entities.StockTransaction;
using StockTransfer = Restaurant.Inventory.Entities.StockTransfer;
using SupplierReturn = Restaurant.Inventory.Entities.SupplierReturn;

namespace Restaurant.Sync.Events;

/// <summary>
/// Kutunun yukarı olay olarak gönderdiği aggregate'ler; olay tipi adı ve aggregate root. Liste tek
/// yerde durur. Ödeme siparişin içinde değil ayrı tabloda durduğu için ayrı bir olay tipidir.
/// </summary>
public static class SyncEventTypes
{
    public const string Order = "Order";
    public const string Payment = "Payment";
    public const string CashSession = "CashSession";
    public const string BusinessDay = "BusinessDay";
    public const string StockCount = "StockCount";
    public const string StockTransfer = "StockTransfer";
    public const string ProductionOrder = "ProductionOrder";
    public const string GoodsReceipt = "GoodsReceipt";
    public const string SupplierReturn = "SupplierReturn";
    public const string StockTransaction = "StockTransaction";

    /// <summary>Olay tipi adından aggregate root tipine.</summary>
    public static IReadOnlyDictionary<string, Type> Aggregates { get; } = new Dictionary<string, Type>(StringComparer.Ordinal)
    {
        [Order] = typeof(OrderAggregate),
        [Payment] = typeof(PaymentEntity),
        [CashSession] = typeof(CashSession),
        [BusinessDay] = typeof(BusinessDay),
        [StockCount] = typeof(StockCount),
        [StockTransfer] = typeof(StockTransfer),
        [ProductionOrder] = typeof(ProductionOrder),
        [GoodsReceipt] = typeof(GoodsReceipt),
        [SupplierReturn] = typeof(SupplierReturn),
        [StockTransaction] = typeof(StockTransaction)
    };
}
