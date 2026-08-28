using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Shared.Dtos
{
    /// <summary>
    /// bkz. REST-220 - kasa raporu/kasiyer karşılaştırması/dışa aktarım filtresi. OrganizationUnitId
    /// BİLEREK opsiyonel-ambient-fallback'lidir (GetDiscountMarginReportAsync İLE AYNI desen DEĞİL -
    /// null iken TÜM erişilebilir şubeler değil, o anki ambient şube kullanılır), çünkü iş günü
    /// sınırları (DayStartHour) şubeye özeldir - tek bir DayStartHour olmadan tarih aralığı
    /// hesaplanamaz (bkz. CashSessionAppService.GetFilteredClosedSessionsAsync).
    /// </summary>
    public class GetCashSessionReportInput : PagedAndSortedResultRequestDto
    {
        public DateOnly FromBusinessDate { get; set; }

        public DateOnly ToBusinessDate { get; set; }

        public Guid? OrganizationUnitId { get; set; }

        public Guid? CashierUserId { get; set; }
    }
}
