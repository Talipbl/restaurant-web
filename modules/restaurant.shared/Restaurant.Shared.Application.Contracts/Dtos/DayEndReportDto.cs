using System;
using System.Collections.Generic;

namespace Restaurant.Shared.Dtos
{
    /// <summary>bkz. REST-219 - gün sonu (Z) raporu. DÖNDÜRÜLEN her satır, kapanış anında hesaplanıp saklanmış SABİT bir görünümdür (bkz. DayEndReport sınıf üstü açıklaması).</summary>
    public class DayEndReportDto
    {
        public Guid Id { get; set; }

        public Guid BusinessDayId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public DateOnly BusinessDate { get; set; }

        public DateTime GeneratedAt { get; set; }

        public Guid GeneratedByUserId { get; set; }

        public string? GeneratedByUserName { get; set; }


        public DateTime? RegeneratedAt { get; set; }

        public Guid? RegeneratedByUserId { get; set; }

        public string? RegeneratedByUserName { get; set; }


        public int RegenerationCount { get; set; }

        public DayEndReportSalesSectionDto Sales { get; set; } = new();

        public DayEndReportCashSectionDto Cash { get; set; } = new();

        public DayEndReportOperationSectionDto Operation { get; set; } = new();
    }

    public class DayEndReportSalesSectionDto
    {
        public decimal GrossRevenue { get; set; }
        public decimal VatAmount { get; set; }
        public decimal DiscountAmount { get; set; }
        public decimal NetRevenueAfterDiscount { get; set; }

        /// <summary>bkz. REST-219 kuralı - asıl gösterge.</summary>
        public decimal NetRevenueExcludingVat { get; set; }

        public int OrderCount { get; set; }

        public decimal AverageOrderAmount => OrderCount == 0 ? 0 : Math.Round(NetRevenueAfterDiscount / OrderCount, 2);

        /// <summary>bkz. REST-219 - bu sistemde misafir/kuver sayısı takip edilmediğinden HER ZAMAN null; sahte bir değer üretilmez.</summary>
        public decimal? AveragePerPerson { get; set; }

        public List<AmountByKeyDto> PaymentBreakdown { get; set; } = new();
        public List<AmountByKeyDto> ServiceTypeBreakdown { get; set; } = new();
        public List<AmountByKeyDto> SalesChannelBreakdown { get; set; } = new();
    }

    public class DayEndReportCashSectionDto
    {
        public int CashSessionCount { get; set; }

        /// <summary>İşaretli - eksi=toplam açık, artı=toplam fazla (bkz. REST-216/220).</summary>
        public decimal TotalCashDifference { get; set; }
    }

    public class DayEndReportOperationSectionDto
    {
        public int CancelledOrderCount { get; set; }
        public int CompLineCount { get; set; }
        public decimal CompAmount { get; set; }
        public int WasteLineCount { get; set; }
        public decimal WasteAmount { get; set; }

        public List<DepartmentAmountDto> DepartmentBreakdown { get; set; } = new();
    }

    public class AmountByKeyDto
    {
        public string Key { get; set; } = string.Empty;

        public decimal Amount { get; set; }
    }

    public class DepartmentAmountDto
    {
        /// <summary>Null = atanmamış (bkz. REST-218 - sessizce bir varsayılana düşürülmez).</summary>
        public Guid? DepartmentId { get; set; }

        public string? DepartmentName { get; set; }

        public decimal Amount { get; set; }
    }
}
