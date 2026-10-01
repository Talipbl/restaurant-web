using System;
using System.Collections.Generic;

namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// bkz. REST-224 - saatlik satış yoğunluğu raporunun (Shared.SalesDensityAppService) ham veri
    /// kaynağı. GetBusinessDayLineSalesAsync (REST-222) İLE PARALEL, ondan BAĞIMSIZ bir sorgu -
    /// gruplama (gün×saat/departman/servis tipi/kanal ekseni) BİLEREK burada YAPILMAZ, Department
    /// kavramını bilmeyen Order modülü yalnızca ham gerçekleri döner.
    ///
    /// İKİ AYRI liste olmasının nedeni: Orders, SİPARİŞ SAYISINI (adisyon sayısı - "talebin ne
    /// zaman geldiği") doğru saymak için TÜM kapanmış siparişleri (satırlarının TÜMÜ İptal/İkram/
    /// Zayi olsa bile) içermek ZORUNDA; Lines ise yalnızca departman kırılımı için gereken, satır
    /// bazlı (İptal/İkram/Zayi HARİÇ) net ciro gerçeklerini taşır. Tek bir "satır bazlı" listeye
    /// indirgense, TÜM satırları İptal/İkram/Zayi olan bir sipariş HİÇ satır üretmeyeceğinden
    /// adisyon sayısından sessizce düşerdi.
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
