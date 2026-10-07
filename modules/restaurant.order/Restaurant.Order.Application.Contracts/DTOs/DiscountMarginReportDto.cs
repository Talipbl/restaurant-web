namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// Belirli bir tarih aralığındaki (opsiyonel şube bazlı) siparişlerin indirim/maliyet/marj özeti.
    /// İptal ve Zayi DIŞINDAKİ, İkram DAHİL satırlar üzerinden hesaplanır ("ne kadar indirim verdik").
    /// </summary>
    public class DiscountMarginReportDto
    {
        /// <summary>Sum(Quantity*(UnitPrice+ModifierChargeAmount)) - indirim ÖNCESİ brüt ciro.</summary>
        public decimal GrossRevenue { get; set; }

        /// <summary>Sum(DiscountAmount) - terminal satırlarda KORUNAN indirim dahil (bkz. REST-204).</summary>
        public decimal TotalDiscountAmount { get; set; }

        /// <summary>Sum(LineTotal) - indirim sonrası brüt (KDV dahil) ciro.</summary>
        public decimal NetRevenueAfterDiscount { get; set; }

        /// <summary>Sum(Quantity*UnitCost) - UnitCost null olan satırlar hariç.</summary>
        public decimal TotalCost { get; set; }

        /// <summary>Sum(LineTotal - TaxAmount) - net (KDV hariç) fiyat.</summary>
        public decimal NetRevenueExcludingTax { get; set; }

        /// <summary>(GrossRevenue - GrossRevenue'daki KDV payı) - TotalCost.</summary>
        public decimal MarginBeforeDiscount { get; set; }

        /// <summary>NetRevenueExcludingTax - TotalCost.</summary>
        public decimal MarginAfterDiscount { get; set; }

        public decimal MarginPercentBeforeDiscount { get; set; }

        public decimal MarginPercentAfterDiscount { get; set; }

        public int OrderCount { get; set; }

        public int LineCount { get; set; }
    }
}
