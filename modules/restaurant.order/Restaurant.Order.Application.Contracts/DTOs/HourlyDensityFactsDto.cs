using System;
using System.Collections.Generic;

namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// Saatlik satış yoğunluğu raporunun (Shared.SalesDensityAppService) ham veri kaynağı;
    /// GetBusinessDayLineSalesAsync'ten BAĞIMSIZ bir sorgu. Gruplama burada YAPILMAZ: Order modülü
    /// Department kavramını bilmez, yalnız ham gerçekleri döner.
    ///
    /// İKİ AYRI liste: Orders adisyon sayısı için TÜM kapanmış siparişleri (satırlarının tümü
    /// İptal/İkram/Zayi olsa bile) içerir; Lines yalnız İptal/İkram/Zayi HARİÇ net ciroyu taşır.
    /// Tek satır listesinde, tüm satırları terminal olan sipariş adisyon sayısından düşerdi.
    /// </summary>
    public class HourlyDensityFactsDto
    {
        public List<OrderDensityFactDto> Orders { get; set; } = new();

        public List<LineDensityFactDto> Lines { get; set; } = new();
    }

    /// <summary>
    /// bkz. HourlyDensityFactsDto - kapanmış HER siparişten bir satır (satırlarının durumu ne
    /// olursa olsun). DayOfWeek İŞ GÜNÜNE (BusinessDay.ComputeBusinessDateAsync formülü) göre,
    /// Hour ise HAM açılış saatine göredir - bkz. Jira kuralı: "01:00'deki satış önceki günün
    /// gecesine düşer" (DayOfWeek bir önceki güne kayar) AMA "saat, siparişin açılış anına göre
    /// gruplanır" (Hour KAYMAZ, 01:00 hâlâ saat 1'dir).
    /// </summary>
    public class OrderDensityFactDto
    {
        public Guid OrderId { get; set; }

        /// <summary>System.DayOfWeek değeri (0=Pazar...6=Cumartesi) - İŞ GÜNÜNE göre.</summary>
        public int DayOfWeek { get; set; }

        /// <summary>0-23, HAM açılış saati.</summary>
        public int Hour { get; set; }

        /// <summary>ServiceType enum değeri.</summary>
        public int ServiceType { get; set; }

        /// <summary>SalesChannel enum değeri.</summary>
        public int SalesChannel { get; set; }

        /// <summary>Siparişin İptal/İkram/Zayi HARİÇ satırlarının net (KDV hariç) ciro toplamı.</summary>
        public decimal NetRevenueExcludingVat { get; set; }
    }

    /// <summary>bkz. HourlyDensityFactsDto - yalnızca fiilen SATILAN (İptal/İkram/Zayi HARİÇ) satırlar; departman kırılımı için.</summary>
    public class LineDensityFactDto
    {
        public int DayOfWeek { get; set; }

        public int Hour { get; set; }

        /// <summary>Satırın ait olduğu siparişin servis tipi; servis türü filtresinde adet metriğini de doğru daraltmak için gereklidir.</summary>
        public int ServiceType { get; set; }

        public Guid ProductVariantId { get; set; }

        public decimal Quantity { get; set; }

        public decimal NetRevenueExcludingVat { get; set; }
    }
}
