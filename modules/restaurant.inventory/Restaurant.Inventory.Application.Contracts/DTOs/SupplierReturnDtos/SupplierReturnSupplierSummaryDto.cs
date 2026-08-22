using System;

namespace Restaurant.Inventory.Dtos.SupplierReturnDtos
{
    /// <summary>bkz. REST-196 - "iade tutarı tedarikçi bazında raporlanır" kriteri. Cari hesap entegrasyonu kapsam dışı, yalnızca tutar.</summary>
    public class SupplierReturnSupplierSummaryDto
    {
        public Guid SupplierId { get; set; }

        public string SupplierTitle { get; set; }

        public int ReturnCount { get; set; }

        public decimal TotalAmount { get; set; }
    }
}
