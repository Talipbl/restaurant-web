using System;
using System.Collections.Generic;
using Restaurant.Shared.Enums;
using CashMovement = Restaurant.Shared.Entities.CashMovement;
using CashSession = Restaurant.Shared.Entities.CashSession;
using BusinessDay = Restaurant.Shared.Entities.BusinessDay;
using GoodsReceipt = Restaurant.Inventory.Entities.GoodsReceipt;
using OrderAggregate = Restaurant.Order.Entities.Order;
using PaymentEntity = Restaurant.Order.Entities.Payment;
using ProductionOrder = Restaurant.Inventory.Entities.ProductionOrder;
using PurchaseOrder = Restaurant.Inventory.Entities.PurchaseOrder;
using StockCount = Restaurant.Inventory.Entities.StockCount;
using StockTransaction = Restaurant.Inventory.Entities.StockTransaction;
using StockTransfer = Restaurant.Inventory.Entities.StockTransfer;
using SupplierReturn = Restaurant.Inventory.Entities.SupplierReturn;

namespace Restaurant.Sync.Events;

/// <summary>
/// Kutunun yukarı olay olarak gönderdiği aggregate'ler; olay tipi adı ve aggregate root. Liste tek
/// yerde durur. Ödeme siparişin içinde değil ayrı tabloda durduğu için ayrı bir olay tipidir; kasa
/// hareketi de kasa oturumunun içinde değil kendi tablosunda durur.
/// </summary>
public static class SyncEventTypes
{
    public const string Order = "Order";
    public const string Payment = "Payment";
    public const string CashSession = "CashSession";
    public const string CashMovement = "CashMovement";
    public const string BusinessDay = "BusinessDay";
    public const string StockCount = "StockCount";
    public const string StockTransfer = "StockTransfer";
    public const string ProductionOrder = "ProductionOrder";
    public const string GoodsReceipt = "GoodsReceipt";
    public const string SupplierReturn = "SupplierReturn";
    public const string StockTransaction = "StockTransaction";
    public const string PurchaseOrder = "PurchaseOrder";

    /// <summary>
    /// Kutunun olay olarak yakaladığı tipler; bütün yukarı akan tipler bu listededir ve kutu komut yazmaz.
    /// Yeni bir tip listeye girerken komut işareti varsa kaldırılır, yoksa bulutta iki yol aynı kaydı yazar.
    /// </summary>
    public static IReadOnlySet<string> Live { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        Order,
        Payment,
        CashSession,
        CashMovement,
        BusinessDay,
        StockTransaction,
        StockCount,
        StockTransfer,
        ProductionOrder,
        GoodsReceipt,
        SupplierReturn,
        PurchaseOrder
    };

    /// <summary>
    /// Olay, şubenin kendinden önceki bütün olayları bulutta kabul edilmeden gönderilmez mi. Kapanmış
    /// kasa oturumu ve kapanmış iş günü böyledir: bulut kapanışta o oturumun ödemelerinden ve o günün
    /// siparişlerinden hesap yapar (kasa farkı, gün sonu raporu); eksik veriyle hesap yanlış olur.
    /// </summary>
    public static bool WaitsForBranch(object aggregate) =>
        aggregate is CashSession { Status: CashSessionStatus.Closed } or BusinessDay { Status: BusinessDayStatus.Closed };

    /// <summary>Olay tipi adından aggregate root tipine.</summary>
    public static IReadOnlyDictionary<string, Type> Aggregates { get; } = new Dictionary<string, Type>(StringComparer.Ordinal)
    {
        [Order] = typeof(OrderAggregate),
        [Payment] = typeof(PaymentEntity),
        [CashSession] = typeof(CashSession),
        [CashMovement] = typeof(CashMovement),
        [BusinessDay] = typeof(BusinessDay),
        [StockCount] = typeof(StockCount),
        [StockTransfer] = typeof(StockTransfer),
        [ProductionOrder] = typeof(ProductionOrder),
        [GoodsReceipt] = typeof(GoodsReceipt),
        [SupplierReturn] = typeof(SupplierReturn),
        [StockTransaction] = typeof(StockTransaction),
        [PurchaseOrder] = typeof(PurchaseOrder)
    };

    /// <summary>
    /// Kutunun oluşturmadığı, yalnız bulutta var olanı değiştirdiği aggregate'ler. Satınalma siparişini
    /// bulut hazırlar ve gönderir; şube gönderilmiş siparişe mal kabul, kapatma ve iptal yazar.
    /// </summary>
    public static IReadOnlySet<Type> NotCreatableOnBox { get; } = new HashSet<Type>
    {
        typeof(PurchaseOrder)
    };
}
