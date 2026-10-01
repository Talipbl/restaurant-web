using System;

namespace Restaurant.Inventory.Dtos.SupplierReturnDtos
{
    public class GetSupplierReturnSummaryDto
    {
        public DateTime? FromDate { get; set; }

        public DateTime? ToDate { get; set; }
    }
}
