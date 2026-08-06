using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos.GoodsReceiptDtos
{
    public class GoodsReceiptDto : EntityDto<Guid>
    {
        public Guid PurchaseOrderId { get; set; }

        public string PurchaseOrderNumber { get; set; }

        public Guid SupplierId { get; set; }

        public string SupplierTitle { get; set; }

        public DateTime ReceiptDate { get; set; }

        public string DocumentNumber { get; set; }

        public string? Notes { get; set; }

        /// <summary>Siparişin para birimi (GoodsReceipt kendi para birimini tutmaz, PurchaseOrder'dan gelir).</summary>
        public string Currency { get; set; }

        public decimal TotalNetAmount { get; set; }

        public decimal TotalTaxAmount { get; set; }

        public decimal TotalAmount => TotalNetAmount + TotalTaxAmount;

        public Guid OrganizationUnitId { get; set; }

        public List<GoodsReceiptLineDto> Lines { get; set; } = new();

        public DateTime CreationTime { get; set; }

        /// <summary>
        /// Bu belgenin oluşturulması sırasında üretilen, kalıcı olmayan uyarılar (fiyat sapması
        /// eşiği aşımı, aşırı kabul) - bkz. REST-158. Belgeyle birlikte kaydedilmez, yalnızca
        /// CreateAsync yanıtında kullanıcıya gösterilir.
        /// </summary>
        public List<string> Warnings { get; set; } = new();
    }
}
