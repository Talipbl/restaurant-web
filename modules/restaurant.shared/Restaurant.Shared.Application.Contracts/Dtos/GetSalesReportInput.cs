using System;

namespace Restaurant.Shared.Dtos
{
    /// <summary>bkz. REST-222 - GetCashSessionReportInput (REST-220) İLE AYNI iş günü aralığı deseni.</summary>
    public class GetSalesReportInput
    {
        public Guid? OrganizationUnitId { get; set; }

        public DateOnly FromBusinessDate { get; set; }

        public DateOnly ToBusinessDate { get; set; }
    }
}
