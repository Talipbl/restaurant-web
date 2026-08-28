using System;
using System.Collections.Generic;

namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// bkz. REST-219 - gün sonu (Z) raporunun Satış bölümü için Order modülünden istenen TEK
    /// toplu sorgu (DayEndReportGenerator.GenerateAsync tarafından çağrılır). Departman kırılımı
    /// BURADA HESAPLANMAZ - Order, Product'ın Department kavramını bilmiyor (bkz. mevcut mimari
    /// sınır); bunun yerine VariantSales (varyant başına ciro) döner, çağıran taraf (Shared) bunu
    /// Product modülünün varyant->departman eşlemesiyle birleştirir.
    /// </summary>
    public class BusinessDaySalesSummaryDto
    {
        /// <summary>KDV DAHİL brüt ciro (indirimden ÖNCE) - bkz. REST-181, UnitPrice her zaman KDV dahildir.</summary>
        public decimal GrossRevenue { get; set; }

        public decimal VatAmount { get; set; }

        /// <summary>bkz. REST-204 - manuel/kampanya indirimi toplamı.</summary>
        public decimal DiscountAmount { get; set; }

        /// <summary>İkram edilen satırların (Status=Comp) İNDİRİMSİZ brüt tutarı toplamı (LineTotal zaten 0'landığından ayrıca hesaplanır).</summary>
        public decimal CompAmount { get; set; }

        public int CompLineCount { get; set; }

        /// <summary>Zayi olan satırların (Status=Waste) brüt tutarı toplamı - CompAmount İLE AYNI hesaplama gerekçesi.</summary>
        public decimal WasteAmount { get; set; }

        public int WasteLineCount { get; set; }

        /// <summary>İndirim SONRASI, KDV DAHİL net ciro - "ortalama adisyon tutarı" bu üzerinden hesaplanır.</summary>
        public decimal NetRevenueAfterDiscount { get; set; }

        /// <summary>bkz. REST-219 kuralı - tutarlar KDV HARİÇ net ciro üzerinden raporlanır (asıl gösterge).</summary>
        public decimal NetRevenueExcludingVat { get; set; }

        /// <summary>Kapanmış (Status=Closed) sipariş sayısı - iptal edilenler DAHİL DEĞİL.</summary>
        public int OrderCount { get; set; }

        public int CancelledOrderCount { get; set; }

        public decimal CashAmount { get; set; }

        public decimal CardAmount { get; set; }

        public decimal MealCardAmount { get; set; }

        public decimal OtherAmount { get; set; }

        /// <summary>Anahtar: (int)ServiceType, değer: o servis tipindeki KDV dahil net ciro (LineTotal toplamı).</summary>
        public Dictionary<int, decimal> RevenueByServiceType { get; set; } = new();

        /// <summary>Anahtar: (int)SalesChannel, değer: o kanaldaki KDV dahil net ciro.</summary>
        public Dictionary<int, decimal> RevenueBySalesChannel { get; set; } = new();

        /// <summary>bkz. sınıf üstü açıklama - departman kırılımı için çağıran tarafa (Shared) döndürülen ham veri.</summary>
        public List<VariantSalesDto> VariantSales { get; set; } = new();
    }

    public class VariantSalesDto
    {
        public Guid ProductVariantId { get; set; }

        /// <summary>KDV dahil net ciro (LineTotal toplamı, terminal olmayan/Comp/Waste hariç Voided de içermez).</summary>
        public decimal Amount { get; set; }
    }
}
