using Restaurant.Shared.Organizations;
using System;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Shared.Entities
{
    /// <summary>
    /// Gün sonu raporu - her iş günü için bir tane. Hesaplanan ve değişmez (immutable) veri içerir. Raporun kendisi, raporu hesaplayan algoritmayı bilmez; yalnızca dışarıdan gelen veriyi uygular. Raporu yeniden hesaplamak için, raporu oluşturan algoritma (DayEndReportGenerator) çağrılır ve yeni veri ile ReplaceWithRegeneratedData() çağrılır. Bu sayede, raporun değişmezliği korunur ve denetim izi kaybolmaz.
    /// </summary>
    public class DayEndReport : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid BusinessDayId { get; private set; }

        public DateOnly BusinessDate { get; private set; }

        public Guid? TenantId { get; private set; }

        public Guid OrganizationUnitId { get; set; }

        // Satış verileri
        public decimal GrossRevenue { get; private set; }
        public decimal VatAmount { get; private set; }
        public decimal DiscountAmount { get; private set; }
        public decimal CompAmount { get; private set; }
        public int CompLineCount { get; private set; }
        public decimal WasteAmount { get; private set; }
        public int WasteLineCount { get; private set; }
        public decimal NetRevenueAfterDiscount { get; private set; }

        /// <summary>KDV HARİÇ net ciro.</summary>
        public decimal NetRevenueExcludingVat { get; private set; }

        public int OrderCount { get; private set; }
        public int CancelledOrderCount { get; private set; }

        /// <summary>Ödeme tipi/servis tipi/satış kanalı kırılımı - bkz. sınıf üstü açıklama, JSON.</summary>
        public string PaymentBreakdownJson { get; private set; } = "[]";
        public string ServiceTypeBreakdownJson { get; private set; } = "[]";
        public string SalesChannelBreakdownJson { get; private set; } = "[]";

        // Kasa
        public int CashSessionCount { get; private set; }

        /// <summary>İşaretli kasa oturumlarının Difference toplamı.</summary>
        public decimal TotalCashDifference { get; private set; }

        public string DepartmentBreakdownJson { get; private set; } = "[]";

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
        /// Denetim kaydı kaybolmadan, raporun yeniden hesaplanan verisi ile değiştirilmesini sağlar. Bu sayede, raporun değişmezliği korunur ve denetim izi kaybolmaz.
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
    /// Gün sonu raporu verilerini temsil eden sınıf. DayEndReport nesnesi oluşturulurken veya yeniden hesaplanırken kullanılır. Bu sınıf, raporun kendisi tarafından değil, raporu hesaplayan algoritma tarafından oluşturulur ve uygulanır.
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
