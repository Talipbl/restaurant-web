using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos.PurchaseOrderDtos
{
    public class PurchaseOrderDto : EntityDto<Guid>
    {
        public string OrderNumber { get; set; }

        public Guid SupplierId { get; set; }

        public string SupplierTitle { get; set; }

        public DateTime OrderDate { get; set; }

        public DateTime? ExpectedDeliveryDate { get; set; }

        /// <summary>bkz. PurchaseOrderStatus (1=Taslak, 2=Onay Bekliyor, 3=Onaylandı, 4=Gönderildi, 5=Kapalı, 6=İptal)</summary>
        public int Status { get; set; }

        public string Currency { get; set; }

        public string? Notes { get; set; }

        public Guid? ApprovedByUserId { get; set; }

        public DateTime? ApprovedAt { get; set; }

        public decimal TotalNetAmount { get; set; }

        public decimal TotalTaxAmount { get; set; }

        public decimal TotalAmount => TotalNetAmount + TotalTaxAmount;

        public Guid OrganizationUnitId { get; set; }

        public List<PurchaseOrderLineDto> Lines { get; set; } = new();

        public DateTime CreationTime { get; set; }
    }
}
