using System;

namespace Restaurant.Inventory.Dtos.SupplierReturnDtos
{
    /// <summary>Tedarikçi bazında iade tutarı özetidir.</summary>
    public class SupplierReturnSupplierSummaryDto
    {
        public Guid SupplierId { get; set; }

        public string SupplierTitle { get; set; }

        public int ReturnCount { get; set; }

        public decimal TotalAmount { get; set; }
    }
}
