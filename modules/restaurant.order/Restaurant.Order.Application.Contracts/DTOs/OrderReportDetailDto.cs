using System;
using System.Collections.Generic;

namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// bkz. REST-221 - adisyon detayı (denetim amaçlı). OrderDto'yu (hâlâ CreateAsync/GetAsync/
    /// AddLineAsync vb. TÜM mevcut mutasyon uç noktalarının ortak dönüş tipi) BOZMADAN, rapor
    /// ekranına özgü alanları (TableNumber, OpenedByUserId, ClosedAt) ayrı bir DTO'da taşır - bkz.
    /// OrderReportListItemDto üstü açıklaması, aynı "raporun kendi DTO'su" felsefesi. Lines/Payments
    /// MEVCUT OrderLineDto/PaymentDto tiplerini AYNEN kullanır (modifier, indirim, satır durumu,
    /// ödeme kırılımı zaten oradadır - REST-221 AC#2 için yeniden üretmeye gerek yok).
    /// </summary>
    public class OrderReportDetailDto
    {
        public Guid Id { get; set; }

        public string OrderNumber { get; set; } = string.Empty;

        public Guid? TableId { get; set; }

        public string? TableNumber { get; set; }

        public int ServiceType { get; set; }

        public int SalesChannel { get; set; }

        public int Status { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public Guid? OwnerOrganizationUnitId { get; set; }

        public DateTime? OwnershipAcquiredAt { get; set; }

        public long OwnershipVersion { get; set; }

        public DateTime OpenedAt { get; set; }

        public DateTime? ClosedAt { get; set; }

        public Guid? OpenedByUserId { get; set; }

        public decimal TotalAmount { get; set; }

        public decimal TotalTaxAmount { get; set; }

        public List<OrderLineDto> Lines { get; set; } = new();

        public List<PaymentDto> Payments { get; set; } = new();
    }
}
