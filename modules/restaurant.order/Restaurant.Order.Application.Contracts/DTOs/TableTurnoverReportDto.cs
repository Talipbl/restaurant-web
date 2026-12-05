using System;
using System.Collections.Generic;

namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// Masa devir hızı ve doluluk raporu. Yalnız ServiceType=DineIn siparişler dahildir: paket/gel-al
    /// masa kullanmaz. Oturum süresi Order.CreationTime -&gt; Order.ClosedAt arasındaki GERÇEK saat
    /// farkıdır, iş günü sınırında KIRPILMAZ (23:30-00:40 oturumu 70 dakikadır).
    ///
    /// "Servis saatleri" modellenmediği için (BusinessDay 24 saatlik bir penceredir) doluluk oranı
    /// raporun TÜM tarih aralığına göre hesaplanır.
    /// </summary>
    public class TableTurnoverReportDto
    {
        public List<TableTurnoverItemDto> ByTable { get; set; } = new();

        public List<ZoneTurnoverItemDto> ByZone { get; set; } = new();

        /// <summary>Saat dilimi (0-23) bazında, TÜM masalar toplamında doluluk - bkz. Jira "saat dilimi bazında doluluk".</summary>
        public List<HourlyOccupancyItemDto> ByHour { get; set; } = new();

        /// <summary>Hâlâ açık (kapanmamış, "unutulmuş" olabilecek) DineIn adisyon sayısı - ortalama süreden HARİÇ tutulur (bkz. Jira kuralı).</summary>
        public int StillOpenSessionCount { get; set; }

        public List<LongTableSessionDto> OutlierSessions { get; set; } = new();
    }

    public class TableTurnoverItemDto
    {
        public Guid TableId { get; set; }

        public string TableNumber { get; set; } = string.Empty;

        /// <summary>null = atanmamış (bkz. Table.Zone - sessizce bir varsayılana düşürülmez).</summary>
        public string? Zone { get; set; }

        /// <summary>bkz. Jira "devir hızı" - masada AÇILAN toplam DineIn adisyon sayısı (durumu ne olursa olsun).</summary>
        public int OrderCount { get; set; }

        /// <summary>Ortalamaya dahil edilen (kapanmış, aşırı uzun OLMAYAN) oturum sayısı.</summary>
        public int NormalSessionCount { get; set; }

        /// <summary>bkz. OrderSettings.LongDineInSessionThresholdMinutes - ayrıştırılıp işaretlenen oturum sayısı.</summary>
        public int OutlierSessionCount { get; set; }

        public int StillOpenSessionCount { get; set; }

        /// <summary>Yalnızca NormalSessionCount'a göre - hâlâ açık VE aşırı uzun oturumlar HARİÇ (bkz. Jira kuralı).</summary>
        public decimal AverageSessionMinutes { get; set; }

        /// <summary>Kapanmış siparişlerin TotalAmount toplamı.</summary>
        public decimal Revenue { get; set; }

        /// <summary>(Normal + Outlier oturum dakikaları toplamı) / rapor aralığı dakikası * 100 - bkz. sınıf üstü açıklaması.</summary>
        public decimal OccupancyRatePercent { get; set; }
    }

    public class ZoneTurnoverItemDto
    {
        /// <summary>"Atanmamış" karşılığı için null.</summary>
        public string? Zone { get; set; }

        public int TableCount { get; set; }

        public int OrderCount { get; set; }

        public decimal AverageSessionMinutes { get; set; }

        public decimal Revenue { get; set; }

        public decimal OccupancyRatePercent { get; set; }
    }

    public class HourlyOccupancyItemDto
    {
        /// <summary>0-23.</summary>
        public int Hour { get; set; }

        public decimal OccupiedMinutes { get; set; }

        /// <summary>OccupiedMinutes / (masa sayısı * 60) * 100.</summary>
        public decimal OccupancyRatePercent { get; set; }
    }

    public class LongTableSessionDto { public Guid OrderId { get; set; } public string OrderNumber { get; set; } = string.Empty; public string TableNumber { get; set; } = string.Empty; public string? Zone { get; set; } public DateTime OpenedAt { get; set; } public DateTime ClosedAt { get; set; } public decimal SessionMinutes { get; set; } public decimal Revenue { get; set; } }

    /// <summary>bkz. GetCashSessionReportInput İLE AYNI iş günü aralığı deseni.</summary>
    public class GetTableTurnoverReportInput
    {
        public Guid? OrganizationUnitId { get; set; }

        public DateOnly FromBusinessDate { get; set; }

        public DateOnly ToBusinessDate { get; set; }

        public Guid? TableId { get; set; }
        public string? Zone { get; set; }
    }
}
