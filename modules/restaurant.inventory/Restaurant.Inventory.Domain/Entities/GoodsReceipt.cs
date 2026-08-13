using Restaurant.Shared.Organizations;
using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// Mal kabul (goods receipt) aggregate root'u - bir satın alma siparişine karşı, kısmen veya
    /// tamamen yapılan bir teslim alma olayının belgesi (bkz. REST-144/157/158). StockTransaction
    /// gibi, oluşturulduktan sonra DEĞİŞTİRİLMEZ (immutable) - stok/maliyet güncellemesi
    /// (InventoryManager.AddStockAsync) ve PurchaseOrderLine.ReceivedQuantity artışı, bu belgenin
    /// oluşturulmasıyla aynı işlemde AppService tarafında orkestre edilir (bkz.
    /// GoodsReceiptAppService). Şube bazlıdır (IMultiOrganizationUnit) - PurchaseOrder ile aynı
    /// şubede tutulur.
    /// </summary>
    public class GoodsReceipt : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid PurchaseOrderId { get; private set; }

        public DateTime ReceiptDate { get; private set; }

        /// <summary>İrsaliye/fatura numarası (bkz. REST-158: "referans olarak saklanıyor").</summary>
        public string DocumentNumber { get; private set; }

        public string? Notes { get; private set; }

        public decimal TotalNetAmount { get; private set; }

        public decimal TotalTaxAmount { get; private set; }

        public Guid? TenantId { get; private set; }

        public Guid OrganizationUnitId { get; set; }

        public virtual ICollection<GoodsReceiptLine> Lines { get; private set; }

        protected GoodsReceipt()
        {
            Lines = new List<GoodsReceiptLine>();
        }

        public GoodsReceipt(
            Guid id,
            Guid purchaseOrderId,
            Guid organizationUnitId,
            DateTime receiptDate,
            string documentNumber,
            string? notes = null
        ) : base(id)
        {
            PurchaseOrderId = purchaseOrderId;
            OrganizationUnitId = organizationUnitId;
            SetReceiptDate(receiptDate);
            SetDocumentNumber(documentNumber);
            Notes = notes;

            Lines = new List<GoodsReceiptLine>();
            TotalNetAmount = 0;
            TotalTaxAmount = 0;
        }

        public void SetReceiptDate(DateTime receiptDate)
        {
            ReceiptDate = receiptDate.Date;
        }

        public void SetDocumentNumber(string documentNumber)
        {
            DocumentNumber = Check.NotNullOrWhiteSpace(
                documentNumber, nameof(documentNumber), GoodsReceiptConsts.MaxDocumentNumberLength);
        }

        /// <summary>
        /// Kabul satırı ekler. Yalnızca belge ilk oluşturulurken (AppService.CreateAsync içinde,
        /// insert'ten önce) çağrılmalıdır - GoodsReceipt daha sonra düzenlenemez (bkz. sınıf
        /// doc comment'i), dolayısıyla bilinçli olarak "sonradan satır ekleme" API'si sunulmaz.
        /// </summary>
        public GoodsReceiptLine AddLine(
            int purchaseOrderLineId,
            Guid ingredientDefinitionId,
            decimal quantity,
            string purchaseUnitCode,
            decimal unitPrice,
            decimal taxRate,
            bool isOverReceipt,
            decimal orderedUnitPrice,
            string? batchNumber = null,
            DateTime? expirationDate = null)
        {
            var line = new GoodsReceiptLine(
                purchaseOrderLineId, ingredientDefinitionId, quantity, purchaseUnitCode,
                unitPrice, taxRate, isOverReceipt, orderedUnitPrice, batchNumber, expirationDate);

            Lines.Add(line);
            RecalculateTotals();
            return line;
        }

        private void RecalculateTotals()
        {
            TotalNetAmount = Lines.Sum(l => l.LineNetAmount);
            TotalTaxAmount = Lines.Sum(l => l.LineTaxAmount);
        }
    }
}
