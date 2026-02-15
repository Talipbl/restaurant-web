using System;
using System.Collections.Generic;
using System.Text;

namespace Restaurant.Inventory
{
    public enum UnitType
    {
        Weight = 1,
        Volume = 2,
        Count = 3
    }

    public enum StockTransactionType
    {
        Purchase = 1,      // Satın alma
        Sale = 2,          // Satış (sipariş)
        Adjustment = 3,    // Düzeltme/sayım
        Waste = 4,         // Fire/kayıp
        Return = 5         // İade
    }
}
