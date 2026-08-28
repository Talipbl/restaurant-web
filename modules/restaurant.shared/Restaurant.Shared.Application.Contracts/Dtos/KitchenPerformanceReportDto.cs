using System;
using System.Collections.Generic;

namespace Restaurant.Shared.Dtos
{
    /// <summary>
    /// bkz. REST-229 - mutfak hazırlık süresi raporu. Order.GetKitchenPerformanceFactsAsync'ten
    /// (ham gerçekler - YALNIZCA FiredAt/ReadyAt/DeliveredAt'ının ÜÇÜ DE dolu olan satırlar, bkz. o
    /// DTO'nun sınıf üstü açıklaması) gelen veriyi Department'ı bilen bu tarafta üç süre metriğine
    /// ve dört kırılıma çevirir. Damgalar eklenmeden ÖNCEKİ dönem için TÜM listeler BOŞ döner -
    /// uydurma bir süre üretilmez (bkz. Jira kuralı).
    /// </summary>
    public class KitchenPerformanceReportDto
    {
        public DurationMetricsDto Overall { get; set; } = new();

        public List<DepartmentDurationItemDto> ByDepartment { get; set; } = new();

        public List<VariantDurationItemDto> ByVariant { get; set; } = new();

        /// <summary>Saat (0-23) bazında - bkz. Jira "yoğunlukta ne kadar uzuyor" (REST-224 ile birlikte okunur).</summary>
        public List<HourlyDurationItemDto> ByHour { get; set; } = new();

        /// <summary>bkz. SharedSettings.KitchenPrepTimeThresholdMinutes - rapor ANINDAKİ değerin bir görüntüsü, şeffaflık için.</summary>
        public int PrepTimeThresholdMinutes { get; set; }

        /// <summary>PrepMinutes eşiği aşan satırlar - bkz. Jira "eşik aşımı listesi ve uyarı".</summary>
        public List<OverThresholdLineDto> OverThreshold { get; set; } = new();
    }

    public class DurationMetricsDto
    {
        public int LineCount { get; set; }

        /// <summary>FiredAt -> ReadyAt (mutfak performansı).</summary>
        public decimal AveragePrepMinutes { get; set; }

        /// <summary>ReadyAt -> DeliveredAt (servis performansı).</summary>
        public decimal AverageServiceDelayMinutes { get; set; }

        /// <summary>FiredAt -> DeliveredAt (müşterinin algıladığı toplam süre).</summary>
        public decimal AverageTotalMinutes { get; set; }
    }

    /// <summary>DepartmentId=null - bkz. VariantDepartmentDto (REST-218/219): "atanmamış" sessizce bir varsayılana düşürülmez.</summary>
    public class DepartmentDurationItemDto
    {
        public Guid? DepartmentId { get; set; }

        public string? DepartmentName { get; set; }

        public DurationMetricsDto Metrics { get; set; } = new();
    }

    public class VariantDurationItemDto
    {
        public Guid ProductVariantId { get; set; }

        public string? ProductVariantName { get; set; }

        public DurationMetricsDto Metrics { get; set; } = new();
    }

    public class HourlyDurationItemDto
    {
        /// <summary>0-23.</summary>
        public int Hour { get; set; }

        public DurationMetricsDto Metrics { get; set; } = new();
    }

    public class OverThresholdLineDto
    {
        public Guid OrderId { get; set; }

        public Guid ProductVariantId { get; set; }

        public string? ProductVariantName { get; set; }

        public decimal PrepMinutes { get; set; }
    }

    /// <summary>bkz. GetCashSessionReportInput (REST-220) İLE AYNI iş günü aralığı deseni.</summary>
    public class GetKitchenPerformanceReportInput
    {
        public Guid? OrganizationUnitId { get; set; }

        public DateOnly FromBusinessDate { get; set; }

        public DateOnly ToBusinessDate { get; set; }

        /// <summary>Yalnız bu gelir merkezine bağlı varyantlar. Boşsa tüm departmanlar.</summary>
        public Guid? DepartmentId { get; set; }

        /// <summary>Yalnız seçili ürün varyantı. Boşsa tüm varyantlar.</summary>
        public Guid? ProductVariantId { get; set; }

        /// <summary>FiredAt saati (0-23). Boşsa tüm saatler.</summary>
        public int? Hour { get; set; }
    }
}
