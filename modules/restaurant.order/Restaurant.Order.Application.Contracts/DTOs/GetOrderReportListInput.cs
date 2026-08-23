using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Order.Dtos
{
    /// <summary>
    /// bkz. REST-221 - adisyon raporu, GetCashSessionReportInput (REST-220) İLE AYNI iş günü
    /// aralığı deseni: OrganizationUnitId BİLEREK zorunlu-ambient-fallback'lidir - iş günü sınırları
    /// şubeye özel olduğundan (DayStartHour) tek bir şube olmadan tarih aralığı hesaplanamaz.
    /// </summary>
    public class GetOrderReportListInput : PagedAndSortedResultRequestDto
    {
        public Guid? OrganizationUnitId { get; set; }

        public DateOnly FromBusinessDate { get; set; }

        public DateOnly ToBusinessDate { get; set; }

        public Guid? TableId { get; set; }

        /// <summary>Siparişi açan kullanıcı (bkz. Order.CreatorId - audit alanı, ayrı bir alan tutulmaz).</summary>
        public Guid? OpenedByUserId { get; set; }

        /// <summary>ServiceType enum değeri.</summary>
        public int? ServiceType { get; set; }

        /// <summary>SalesChannel enum değeri.</summary>
        public int? SalesChannel { get; set; }
    }
}
