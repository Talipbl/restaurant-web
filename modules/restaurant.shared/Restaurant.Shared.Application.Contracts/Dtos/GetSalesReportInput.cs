using System;

namespace Restaurant.Shared.Dtos
{
    /// <summary>İş günü aralığı deseni.</summary>
    public class GetSalesReportInput
    {
        public Guid? OrganizationUnitId { get; set; }

        public DateOnly FromBusinessDate { get; set; }

        public DateOnly ToBusinessDate { get; set; }

        public Guid? DepartmentId { get; set; }

        public Guid? ProductVariantId { get; set; }

        public int? ServiceType { get; set; }
    }
}
