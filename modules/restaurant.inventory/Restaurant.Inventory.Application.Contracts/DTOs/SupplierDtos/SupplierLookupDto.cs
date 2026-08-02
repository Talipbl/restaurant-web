using System;

namespace Restaurant.Inventory.Dtos.SupplierDtos
{
    public class SupplierLookupDto
    {
        public Guid Id { get; set; }

        public string Title { get; set; }

        public string Code { get; set; }

        public string IdentityNumber { get; set; }
    }
}
