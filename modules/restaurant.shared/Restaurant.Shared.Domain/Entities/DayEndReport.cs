using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// bkz. REST-219 - gün sonu (Z) raporu. Kapanış anında HESAPLANIP SAKLANAN, DEĞİŞMEZ bir mali
    /// belge (OrderLine'da fiyat/maliyet dondurma kararının - REST-99 - AYNI refleksi): geçmiş bir
    /// günün raporu, sonradan yapılan düzeltmelerden (fiyat değişikliği, ürün silme, maliyet
    /// güncellemesi) ETKİLENMEMELİDİR. Bu yüzden JSON kırılım sütunları (PaymentBreakdownJson vb.)
    /// bilinçli olarak bir "kayıtlı görünüm" DEĞİL, o an hesaplanmış SABİT bir metin bloğudur -
    /// ilişkisel olarak yeniden sorgulanmaz, olduğu gibi okunur (bkz. sınıf altındaki
    /// ReplaceWithRegeneratedData - TEK değişiklik yolu, bilinçli ve denetlenebilir).
    ///
    /// Şube başına bir BusinessDay'e (REST-215) en fazla BİR rapor karşılık gelir - bkz.
    /// DayEndReportManager.CreateAsync (BusinessDayId üzerinde uygulama/DB seviyesi benzersizlik).
    /// </summary>
    public class DayEndReport : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid BusinessDayId { get; private set; }

        public DateOnly BusinessDate { get; private set; }

        public Guid? TenantId { get; private set; }

        public Guid OrganizationUnitId { get; set; }

        /* ========================================
         * SATIŞ
         * ======================================== */
        public decimal GrossRevenue { get; private set; }
        public decimal VatAmount { get; private set; }
        public decimal DiscountAmount { get; private set; }
        public decimal CompAmount { get; private set; }
        public int CompLineCount { get; private set; }
        public decimal WasteAmount { get; private set; }
        public int WasteLineCount { get; private set; }
        public decimal NetRevenueAfterDiscount { get; private set; }

        /// <summary>bkz. REST-219 kuralı - asıl gösterge: KDV HARİÇ net ciro.</summary>
        public decimal NetRevenueExcludingVat { get; private set; }

        public int OrderCount { get; private set; }
        public int CancelledOrderCount { get; private set; }

        /// <summary>Ödeme tipi/servis tipi/satış kanalı kırılımı - bkz. sınıf üstü açıklama, JSON.</summary>
        public string PaymentBreakdownJson { get; private set; } = "[]";
        public string ServiceTypeBreakdownJson { get; private set; } = "[]";
        public string SalesChannelBreakdownJson { get; private set; } = "[]";

        /* ========================================
         * KASA
         * ======================================== */
        public int CashSessionCount { get; private set; }

        /// <summary>İşaretli - kapanmış kasa oturumlarının Difference toplamı (bkz. REST-216/220).</summary>
        public decimal TotalCashDifference { get; private set; }

        /* ========================================
         * OPERASYON
         * ======================================== */
        public string DepartmentBreakdownJson { get; private set; } = "[]";

        /* ========================================
         * DENETİM / DEĞİŞMEZLİK
         * ======================================== */
        public DateTime GeneratedAt { get; private set; }
        public Guid GeneratedByUserId { get; private set; }
        public DateTime? RegeneratedAt { get; private set; }
        public Guid? RegeneratedByUserId { get; private set; }
        public int RegenerationCount { get; private set; }

        protected DayEndReport()
        {
        }

        public DayEndReport(
            Guid id,
            Guid organizationUnitId,
            Guid businessDayId,
            DateOnly businessDate,
            DayEndReportData data,
            Guid generatedByUserId,
            DateTime generatedAt
        ) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            BusinessDayId = businessDayId;
            BusinessDate = businessDate;
            GeneratedByUserId = generatedByUserId;
            GeneratedAt = generatedAt;

            ApplyData(data);
        }

        /// <summary>
        /// bkz. sınıf üstü açıklama - raporu değiştirmenin TEK yolu. Bilinçli olarak "Update" değil
        /// "Regenerate" adını taşır ve her çağrıda RegenerationCount'u artırır - denetim izi asla
        /// sessizce kaybolmaz (kaçıncı kez yeniden hesaplandığı her zaman görünür kalır).
        /// </summary>
        public void ReplaceWithRegeneratedData(DayEndReportData data, Guid regeneratedByUserId, DateTime regeneratedAt)
        {
            ApplyData(data);
            RegeneratedAt = regeneratedAt;
            RegeneratedByUserId = regeneratedByUserId;
            RegenerationCount++;
        }

        private void ApplyData(DayEndReportData data)
        {
            GrossRevenue = data.GrossRevenue;
            VatAmount = data.VatAmount;
            DiscountAmount = data.DiscountAmount;
            CompAmount = data.CompAmount;
            CompLineCount = data.CompLineCount;
            WasteAmount = data.WasteAmount;
            WasteLineCount = data.WasteLineCount;
            NetRevenueAfterDiscount = data.NetRevenueAfterDiscount;
            NetRevenueExcludingVat = data.NetRevenueExcludingVat;
            OrderCount = data.OrderCount;
            CancelledOrderCount = data.CancelledOrderCount;
            PaymentBreakdownJson = Check.NotNull(data.PaymentBreakdownJson, nameof(data.PaymentBreakdownJson));
            ServiceTypeBreakdownJson = Check.NotNull(data.ServiceTypeBreakdownJson, nameof(data.ServiceTypeBreakdownJson));
            SalesChannelBreakdownJson = Check.NotNull(data.SalesChannelBreakdownJson, nameof(data.SalesChannelBreakdownJson));
            CashSessionCount = data.CashSessionCount;
            TotalCashDifference = data.TotalCashDifference;
            DepartmentBreakdownJson = Check.NotNull(data.DepartmentBreakdownJson, nameof(data.DepartmentBreakdownJson));
        }
    }

    /// <summary>
    /// bkz. DayEndReport - hem ilk üretimde hem yeniden hesaplamada AYNI veri şeklini taşıyan,
    /// entity'nin DIŞINDA hesaplanmış (DayEndReportGenerator tarafından, cross-module) salt veri
    /// taşıyıcısı. Entity'nin kendisi bu veriyi NASIL hesaplayacağını bilmez - yalnızca uygular.
    /// </summary>
    public class DayEndReportData
    {
        public decimal GrossRevenue { get; set; }
        public decimal VatAmount { get; set; }
        public decimal DiscountAmount { get; set; }
        public decimal CompAmount { get; set; }
        public int CompLineCount { get; set; }
        public decimal WasteAmount { get; set; }
        public int WasteLineCount { get; set; }
        public decimal NetRevenueAfterDiscount { get; set; }
        public decimal NetRevenueExcludingVat { get; set; }
        public int OrderCount { get; set; }
        public int CancelledOrderCount { get; set; }
        public string PaymentBreakdownJson { get; set; } = "[]";
        public string ServiceTypeBreakdownJson { get; set; } = "[]";
        public string SalesChannelBreakdownJson { get; set; } = "[]";
        public int CashSessionCount { get; set; }
        public decimal TotalCashDifference { get; set; }
        public string DepartmentBreakdownJson { get; set; } = "[]";
    }
}
