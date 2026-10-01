using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos.SupplierReturnDtos
{
    public class SupplierReturnDto : EntityDto<Guid>
    {
        public Guid GoodsReceiptId { get; set; }

        public string GoodsReceiptDocumentNumber { get; set; }

        public Guid SupplierId { get; set; }

        public string SupplierTitle { get; set; }

        public DateTime ReturnDate { get; set; }

        public string DocumentNumber { get; set; }

        public string? Notes { get; set; }

        public decimal TotalAmount { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public List<SupplierReturnLineDto> Lines { get; set; } = new();

        public DateTime CreationTime { get; set; }
    }
}
