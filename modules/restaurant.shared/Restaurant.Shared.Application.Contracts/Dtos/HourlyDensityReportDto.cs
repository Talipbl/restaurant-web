using System;
using System.Collections.Generic;

namespace Restaurant.Shared.Dtos
{
    /// <summary>
    /// bkz. REST-224 - gün×saat ısı haritası ("hangi gün/saat yoğunuz"). Order.
    /// GetHourlyDensityFactsAsync'ten (REST-224 - ham gerçekler) gelen veriyi burada (Department'ı
    /// bilen taraf) beş görünüme çevirir. Saat, siparişin AÇILIŞ anına göredir (kapanış DEĞİL) -
    /// "talebin ne zaman geldiğini" ölçüyoruz. Gün, İŞ GÜNÜNE göredir (REST-215) - 01:00'deki bir
    /// satış önceki günün ısı haritası hücresine düşer, AMA saat hâlâ 01'dir (kaymaz).
    /// </summary>
    public class HourlyDensityReportDto
    {
        /// <summary>DayOfWeek(0-6)×Hour(0-23) ısı haritası hücreleri - boş kombinasyonlar İÇİN DE satır vardır (adet=0), böylece tüketici tam bir 7x24 matris kurabilir.</summary>
        public List<HeatmapCellDto> Heatmap { get; set; } = new();

        public List<DepartmentHourlyItemDto> ByDepartmentHour { get; set; } = new();

        public List<ServiceTypeHourlyItemDto> ByServiceTypeHour { get; set; } = new();

        public List<SalesChannelHourlyItemDto> BySalesChannelHour { get; set; } = new();

        /// <summary>bkz. Jira "dönem karşılaştırması (bu hafta vs geçen hafta)" - girilen aralıkla AYNI uzunlukta, hemen ÖNCESİNDEKİ dönemle karşılaştırma.</summary>
        public PeriodComparisonDto PreviousPeriodComparison { get; set; } = new();
    }

    public class HeatmapCellDto
    {
        /// <summary>System.DayOfWeek değeri (0=Pazar...6=Cumartesi), İŞ GÜNÜNE göre.</summary>
        public int DayOfWeek { get; set; }

        /// <summary>0-23, ham açılış saati.</summary>
        public int Hour { get; set; }

        public int OrderCount { get; set; }

        /// <summary>Fiilen satılan ürün satırı miktarları toplamı (iptal/ikram/zayi hariç).</summary>
        public decimal SoldQuantity { get; set; }

        public decimal NetRevenueExcludingVat { get; set; }

        /// <summary>bkz. Jira "yoğunluk zirveleri" - RAPORDAKİ diğer hücrelerin ortalaması + 1 standart sapmanın üzerinde (REST-225'teki AYNI istatistiksel eşik).</summary>
        public bool IsPeak { get; set; }

        /// <summary>bkz. Jira "ölü saatler" - ortalama - 1 standart sapmanın altında (adet=0 dahil).</summary>
        public bool IsDead { get; set; }
    }

    public class DepartmentHourlyItemDto
    {
        /// <summary>null = atanmamış (bkz. VariantDepartmentDto - sessizce bir varsayılana düşürülmez).</summary>
        public Guid? DepartmentId { get; set; }

        public string? DepartmentName { get; set; }

        public int Hour { get; set; }

        public decimal NetRevenueExcludingVat { get; set; }
    }

    public class ServiceTypeHourlyItemDto
    {
        /// <summary>ServiceType enum değeri.</summary>
        public int ServiceType { get; set; }

        public int Hour { get; set; }

        public int OrderCount { get; set; }

        public decimal NetRevenueExcludingVat { get; set; }
    }

    public class SalesChannelHourlyItemDto
    {
        /// <summary>SalesChannel enum değeri.</summary>
        public int SalesChannel { get; set; }

        public int Hour { get; set; }

        public int OrderCount { get; set; }

        public decimal NetRevenueExcludingVat { get; set; }
    }

    public class PeriodComparisonDto
    {
        public int CurrentOrderCount { get; set; }

        public decimal CurrentNetRevenueExcludingVat { get; set; }

        public DateOnly PreviousFromBusinessDate { get; set; }

        public DateOnly PreviousToBusinessDate { get; set; }

        public int PreviousOrderCount { get; set; }

        public decimal PreviousNetRevenueExcludingVat { get; set; }

        /// <summary>Önceki dönem 0 ise null (bölme tanımsız - sahte bir yüzde üretilmez).</summary>
        public decimal? OrderCountChangePercent { get; set; }

        public decimal? RevenueChangePercent { get; set; }
    }

    /// <summary>bkz. GetCashSessionReportInput (REST-220) İLE AYNI iş günü aralığı deseni.</summary>
    public class GetHourlyDensityReportInput
    {
        public Guid? OrganizationUnitId { get; set; }

        public DateOnly FromBusinessDate { get; set; }

        public DateOnly ToBusinessDate { get; set; }

        /// <summary>ServiceType enum değeri; ısı haritası ve dönem karşılaştırmasını bu servis türüyle sınırlar.</summary>
        public int? ServiceType { get; set; }
    }
}
