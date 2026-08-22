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
    /// Tedarikçiye iade (bozuk/eksik mal) belgesi - bkz. REST-196. Mal kabulün ikizi: bir
    /// GoodsReceipt'e bağlanır, iade edilen miktar o kabuldeki miktarı aşamaz. GoodsReceipt gibi
    /// oluşturulduktan sonra DEĞİŞTİRİLEMEZ (immutable) - stok çıkışı/maliyet yeniden hesabı
    /// (InventoryManager.ReturnStockToSupplierAsync) bu belgenin oluşturulmasıyla aynı işlemde
    /// AppService tarafında orkestre edilir (bkz. SupplierReturnAppService).
    /// </summary>
    public class SupplierReturn : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        public Guid GoodsReceiptId { get; private set; }

        /// <summary>
        /// bkz. REST-196 - PurchaseOrder.SupplierId'den CREATE ANINDA kopyalanır (denormalize).
        /// Tedarikçi bazlı raporlama için join zinciri gerektirmez; tarihsel doğruluk için
        /// sonradan değişmez.
        /// </summary>
        public Guid SupplierId { get; private set; }

        public DateTime ReturnDate { get; private set; }

        public string DocumentNumber { get; private set; }

        public string? Notes { get; private set; }

        public decimal TotalAmount { get; private set; }

        public Guid? TenantId { get; private set; }

        public Guid OrganizationUnitId { get; set; }

        public virtual ICollection<SupplierReturnLine> Lines { get; private set; }

        protected SupplierReturn()
        {
            Lines = new List<SupplierReturnLine>();
        }

        public SupplierReturn(
            Guid id,
            Guid goodsReceiptId,
            Guid supplierId,
            Guid organizationUnitId,
            DateTime returnDate,
            string documentNumber,
            string? notes = null
        ) : base(id)
        {
            GoodsReceiptId = goodsReceiptId;
            SupplierId = supplierId;
            OrganizationUnitId = organizationUnitId;
            SetReturnDate(returnDate);
            SetDocumentNumber(documentNumber);
            Notes = notes;

            Lines = new List<SupplierReturnLine>();
            TotalAmount = 0;
        }

        public void SetReturnDate(DateTime returnDate)
        {
            ReturnDate = returnDate.Date;
        }

        public void SetDocumentNumber(string documentNumber)
        {
            DocumentNumber = Check.NotNullOrWhiteSpace(
                documentNumber, nameof(documentNumber), SupplierReturnConsts.MaxDocumentNumberLength);
        }

        /// <summary>
        /// İade satırı ekler. Yalnızca belge ilk oluşturulurken (AppService.CreateAsync içinde,
        /// insert'ten önce) çağrılmalıdır - SupplierReturn daha sonra düzenlenemez (bkz. sınıf
        /// doc comment'i).
        /// </summary>
        public SupplierReturnLine AddLine(
            int goodsReceiptLineId,
            Guid ingredientDefinitionId,
            decimal quantity,
            string purchaseUnitCode,
            decimal unitCostAtReceipt,
            SupplierReturnReasonType reasonType,
            string? reasonNote)
        {
            var line = new SupplierReturnLine(
                goodsReceiptLineId, ingredientDefinitionId, quantity, purchaseUnitCode,
                unitCostAtReceipt, reasonType, reasonNote);

            Lines.Add(line);
            RecalculateTotal();
            return line;
        }

        private void RecalculateTotal()
        {
            TotalAmount = Lines.Sum(l => l.LineAmount);
        }
    }
}
