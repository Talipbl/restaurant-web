using System;

namespace Restaurant.Inventory.Dtos.CostReportDtos
{
    /// <summary>bkz. REST-178 - tek bir malzemenin maliyet geçmişi drill-down satırı.</summary>
    public class IngredientCostHistoryDto
    {
        public DateTime ChangedAt { get; set; }
        public decimal OldUnitCost { get; set; }
        public decimal NewUnitCost { get; set; }
        public string Currency { get; set; }
        public string? ReferenceNumber { get; set; }

        /// <summary>Otomatik değişikliklerde StockTransactionType adı (ör. "Purchase"), manuel düzenlemede null.</summary>
        public string? TransactionType { get; set; }
    }
}
