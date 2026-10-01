using System;
using System.Collections.Generic;

namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// bkz. REST-221 - adisyon listesi satırı. OrderDto'nun (Lines/Payments dahil TAM sipariş)
    /// AKSİNE bilinçli olarak ÖNCEDEN toplanmış bir özet: bir liste ekranının satır bazında
    /// Lines/Payments'i tek tek toplamasını beklemek yerine (BusinessDaySalesSummaryDto/
    /// DiscountMarginReportDto İLE AYNI felsefe - REST-219/185).
    /// </summary>
    public class OrderReportListItemDto
    {
        public Guid Id { get; set; }

        public string OrderNumber { get; set; } = string.Empty;

        public Guid? TableId { get; set; }

        /// <summary>Order modülü İÇİNDE (cross-module DEĞİL) çözülür - bkz. OrderAppService.ResolveTableNumbersAsync.</summary>
        public string? TableNumber { get; set; }

        /// <summary>ServiceType enum değeri.</summary>
        public int ServiceType { get; set; }

        /// <summary>SalesChannel enum değeri.</summary>
        public int SalesChannel { get; set; }

        /// <summary>OrderStatus enum değeri (Open=1, Closed=2, Cancelled=3).</summary>
        public int Status { get; set; }

        public DateTime OpenedAt { get; set; }

        public DateTime? ClosedAt { get; set; }

        /// <summary>bkz. Order.CreatorId (audit) - ham Guid, isim çözümü YAPILMAZ (bkz. PaymentDto.ReceivedByUserId İLE AYNI ilke, Order modülü Identity'ye bağımlı değildir).</summary>
        public Guid? OpenedByUserId { get; set; }

        public int LineCount { get; set; }

        /// <summary>bkz. REST-219 GrossLineAmount İLE AYNI formül - İkram/Zayi/İptal satırları DAHİL, indirimsiz brüt.</summary>
        public decimal GrossAmount { get; set; }

        public decimal DiscountAmount { get; set; }

        /// <summary>Order.TotalAmount - İkram/Zayi/İptal satırları 0 sayılmış NET tutar.</summary>
        public decimal NetAmount { get; set; }

        /// <summary>PaymentType (int) -> toplam tutar.</summary>
        public Dictionary<int, decimal> PaymentBreakdown { get; set; } = new();
    }
}
