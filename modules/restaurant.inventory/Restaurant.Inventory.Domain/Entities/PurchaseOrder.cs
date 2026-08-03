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
    /// Satın alma siparişi aggregate root'u (bkz. REST-143). Şube bazlıdır (IMultiOrganizationUnit) -
    /// merkezi/çoklu şubeye tek siparişle mal alma Faz 2 kapsamı dışıdır (bkz. REST-152).
    /// TotalNetAmount/TotalTaxAmount her zaman satırlardan (satır bazında yuvarlanmış tutarların
    /// toplamı olarak) hesaplanır, dışarıdan set edilemez.
    /// </summary>
    public class PurchaseOrder : FullAuditedAggregateRoot<Guid>, IMultiTenant, IMultiOrganizationUnit
    {
        /// <summary>Geçerli durum geçişleri (bkz. REST-153).</summary>
        private static readonly Dictionary<PurchaseOrderStatus, PurchaseOrderStatus[]> AllowedTransitions = new()
        {
            [PurchaseOrderStatus.Draft] = new[] { PurchaseOrderStatus.PendingApproval, PurchaseOrderStatus.Cancelled },
            [PurchaseOrderStatus.PendingApproval] = new[] { PurchaseOrderStatus.Draft, PurchaseOrderStatus.Approved, PurchaseOrderStatus.Cancelled },
            [PurchaseOrderStatus.Approved] = new[] { PurchaseOrderStatus.Draft, PurchaseOrderStatus.Sent, PurchaseOrderStatus.Cancelled },
            [PurchaseOrderStatus.Sent] = new[] { PurchaseOrderStatus.Closed, PurchaseOrderStatus.Cancelled },
            [PurchaseOrderStatus.Closed] = Array.Empty<PurchaseOrderStatus>(),
            [PurchaseOrderStatus.Cancelled] = Array.Empty<PurchaseOrderStatus>()
        };

        private static readonly PurchaseOrderStatus[] LineEditableStatuses =
        {
            PurchaseOrderStatus.Draft, PurchaseOrderStatus.PendingApproval
        };

        public Guid SupplierId { get; private set; }

        public string OrderNumber { get; private set; }

        public DateTime OrderDate { get; private set; }

        public DateTime? ExpectedDeliveryDate { get; private set; }

        public PurchaseOrderStatus Status { get; private set; }

        /// <summary>Belge düzeyinde para birimi; tüm satırlar bu para biriminde kabul edilir (bkz. REST-152).</summary>
        public string Currency { get; private set; }

        public string? Notes { get; private set; }

        /// <summary>
        /// Onaylayan kullanıcı/zaman - RevertToDraft() ile Taslak'a dönülse dahi TEMİZLENMEZ,
        /// bir önceki onayın izi audit amacıyla korunur (bkz. REST-153: "onay geri alındığında
        /// kim/ne zaman bilgisi audit'te kalıyor"). Yeniden onaylandığında üzerine yazılır.
        /// </summary>
        public Guid? ApprovedByUserId { get; private set; }

        public DateTime? ApprovedAt { get; private set; }

        public decimal TotalNetAmount { get; private set; }

        public decimal TotalTaxAmount { get; private set; }

        public Guid? TenantId { get; set; }

        public Guid OrganizationUnitId { get; set; }

        public virtual ICollection<PurchaseOrderLine> Lines { get; private set; }

        protected PurchaseOrder()
        {
            Lines = new List<PurchaseOrderLine>();
        }

        public PurchaseOrder(
            Guid id,
            Guid organizationUnitId,
            Guid supplierId,
            string orderNumber,
            DateTime orderDate,
            string currency,
            DateTime? expectedDeliveryDate = null,
            string? notes = null
        ) : base(id)
        {
            OrganizationUnitId = organizationUnitId;
            SupplierId = supplierId;
            SetOrderNumber(orderNumber);
            SetOrderDate(orderDate);
            SetCurrency(currency);
            ExpectedDeliveryDate = expectedDeliveryDate;
            Notes = notes;

            Lines = new List<PurchaseOrderLine>();
            Status = PurchaseOrderStatus.Draft;
            TotalNetAmount = 0;
            TotalTaxAmount = 0;
        }

        public void SetOrderNumber(string orderNumber)
        {
            OrderNumber = Check.NotNullOrWhiteSpace(orderNumber, nameof(orderNumber), PurchaseOrderConsts.MaxOrderNumberLength);
        }

        public void SetOrderDate(DateTime orderDate)
        {
            OrderDate = orderDate.Date;
        }

        public void SetExpectedDeliveryDate(DateTime? expectedDeliveryDate)
        {
            ExpectedDeliveryDate = expectedDeliveryDate?.Date;
        }

        public void SetCurrency(string currency)
        {
            Currency = Check.NotNullOrWhiteSpace(
                currency,
                nameof(currency),
                PurchaseOrderConsts.MaxCurrencyLength
            ).ToUpperInvariant();
        }

        public void SetNotes(string? notes)
        {
            Notes = notes;
        }

        #region Satır ekleme/çıkarma/güncelleme (yalnızca Taslak/Onay Bekliyor - bkz. REST-153)

        public PurchaseOrderLine AddLine(
            Guid ingredientDefinitionId,
            decimal quantity,
            string purchaseUnitCode,
            decimal unitPrice,
            decimal taxRate)
        {
            EnsureLinesEditable();

            var line = new PurchaseOrderLine(ingredientDefinitionId, quantity, purchaseUnitCode, unitPrice, taxRate);
            Lines.Add(line);
            RecalculateTotals();
            return line;
        }

        public void RemoveLine(PurchaseOrderLine line)
        {
            EnsureLinesEditable();
            EnsureLineInOrder(line);

            if (Lines.Remove(line))
            {
                RecalculateTotals();
            }
        }

        public void UpdateLine(
            PurchaseOrderLine line,
            decimal quantity,
            string purchaseUnitCode,
            decimal unitPrice,
            decimal taxRate)
        {
            EnsureLinesEditable();
            EnsureLineInOrder(line);

            line.SetPurchaseUnitCode(purchaseUnitCode);
            line.SetQuantity(quantity);
            line.SetUnitPrice(unitPrice);
            line.SetTaxRate(taxRate);
            RecalculateTotals();
        }

        #endregion

        #region Durum akışı (bkz. REST-153)

        public void SubmitForApproval()
        {
            EnsureTransition(PurchaseOrderStatus.PendingApproval);

            if (Lines.Count == 0)
            {
                throw new BusinessException(InventoryErrorCodes.PurchaseOrderMustHaveAtLeastOneLine);
            }

            Status = PurchaseOrderStatus.PendingApproval;
        }

        /// <summary>
        /// Onaylama izni (Procurement.PurchaseOrders.Approve) AppService seviyesinde kontrol
        /// edilir - burada yalnızca durum geçişi doğrulanır (bkz. REST-153: onay, oluşturma
        /// izninden ayrı tutulur).
        /// </summary>
        public void Approve(Guid approvedByUserId, DateTime approvedAt)
        {
            EnsureTransition(PurchaseOrderStatus.Approved);

            Status = PurchaseOrderStatus.Approved;
            ApprovedByUserId = approvedByUserId;
            ApprovedAt = approvedAt;
        }

        /// <summary>
        /// Onaylandı/Onay Bekliyor durumundan Taslak'a döner - satırlarda değişiklik gerektiğinde
        /// kullanılır (bkz. REST-153). ApprovedByUserId/ApprovedAt bilerek TEMİZLENMEZ.
        /// </summary>
        public void RevertToDraft()
        {
            EnsureTransition(PurchaseOrderStatus.Draft);

            Status = PurchaseOrderStatus.Draft;
        }

        public void MarkAsSent()
        {
            EnsureTransition(PurchaseOrderStatus.Sent);

            Status = PurchaseOrderStatus.Sent;
        }

        /// <summary>
        /// Elle kapatma (bkz. REST-153: "hem otomatik ... hem elle mümkün"). Otomatik kapatma,
        /// mal kabul edilen miktarların takip edildiği REST-158 kapsamına girer - bu ticket'ta
        /// (REST-143/152) satırlarda alınan miktar alanı bulunmadığından yalnızca elle kapatma
        /// uygulanır.
        /// </summary>
        public void Close()
        {
            EnsureTransition(PurchaseOrderStatus.Closed);

            Status = PurchaseOrderStatus.Closed;
        }

        /// <summary>
        /// İptal. REST-153: "hiç mal kabul yapılmamış siparişler için mümkün; kısmi kabul görmüş
        /// sipariş iptal edilemez, Kapalı'ya alınır". Mal kabul (goods receipt) takibi REST-158
        /// kapsamına girer ve bu ticket'ta (REST-143) henüz yok - dolayısıyla bu kısıt burada
        /// UYGULANAMAZ; REST-158 satır bazında alınan miktarı eklediğinde bu metot, kısmi kabul
        /// görmüş siparişler için InvalidPurchaseOrderStatusTransition fırlatacak şekilde
        /// güncellenmelidir.
        /// </summary>
        public void Cancel()
        {
            EnsureTransition(PurchaseOrderStatus.Cancelled);

            Status = PurchaseOrderStatus.Cancelled;
        }

        #endregion

        #region Yardımcılar

        private void EnsureLinesEditable()
        {
            if (!LineEditableStatuses.Contains(Status))
            {
                throw new BusinessException(InventoryErrorCodes.PurchaseOrderNotEditableInCurrentStatus)
                    .WithData("Status", Status);
            }
        }

        private void EnsureLineInOrder(PurchaseOrderLine line)
        {
            // Aggregate kendi bütünlüğünü çağırana güvenmeden korumalı: line, BAŞKA bir
            // PurchaseOrder'a ait olabilir (bkz. Order.EnsureLineInOrder - aynı gerekçe).
            if (line == null || !Lines.Contains(line))
            {
                throw new BusinessException(InventoryErrorCodes.PurchaseOrderLineNotFound);
            }
        }

        private void EnsureTransition(PurchaseOrderStatus target)
        {
            if (!AllowedTransitions[Status].Contains(target))
            {
                throw new BusinessException(InventoryErrorCodes.InvalidPurchaseOrderStatusTransition)
                    .WithData("CurrentStatus", Status)
                    .WithData("TargetStatus", target);
            }
        }

        private void RecalculateTotals()
        {
            TotalNetAmount = Lines.Sum(l => l.LineNetAmount);
            TotalTaxAmount = Lines.Sum(l => l.LineTaxAmount);
        }

        #endregion
    }
}
