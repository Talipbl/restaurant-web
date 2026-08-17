namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// bkz. REST-185 - belirli bir tarih aralığındaki (opsiyonel şube bazlı) siparişlerin indirim/
    /// maliyet/marj özeti. Terminal olmayan (İptal/Zayi DIŞINDAKİ, İkram DAHİL - bkz. REST-204
    /// "ne kadar indirim verdik" felsefesi) satırlar üzerinden hesaplanır.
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

        /// <summary>Sum(LineTotal - TaxAmount) - bkz. REST-181 net (KDV hariç) fiyat.</summary>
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
