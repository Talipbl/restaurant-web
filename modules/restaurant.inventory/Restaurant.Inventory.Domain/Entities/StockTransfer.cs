using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// Şubeler arası stok transferi aggregate root'u. BİLEREK <c>IMultiOrganizationUnit</c> UYGULAMAZ:
    /// belge iki şubeyi (kaynak+hedef) ilgilendirir, tek bir OrganizationUnitId ile global filtreye tabi
    /// tutulursa karşı şube belgeyi hiç göremez. Görünürlük bunun yerine repository sorgusunda AÇIKÇA
    /// "kaynak VEYA hedef eşleşiyor mu" seklinde ele alınır, otomatik global filtreye bırakılmaz.
    /// </summary>
    public class StockTransfer : FullAuditedAggregateRoot<Guid>, IMultiTenant
    {
        private static readonly Dictionary<StockTransferStatus, StockTransferStatus[]> AllowedTransitions = new()
        {
            [StockTransferStatus.Draft] = new[] { StockTransferStatus.Sent, StockTransferStatus.Cancelled },
            [StockTransferStatus.Sent] = new[] { StockTransferStatus.Received, StockTransferStatus.Cancelled },
            [StockTransferStatus.Received] = Array.Empty<StockTransferStatus>(),
            [StockTransferStatus.Cancelled] = Array.Empty<StockTransferStatus>()
        };

        public Guid SourceOrganizationUnitId { get; private set; }

        public Guid DestinationOrganizationUnitId { get; private set; }

        public string TransferNumber { get; private set; }

        public StockTransferStatus Status { get; private set; }

        public DateTime? SentAt { get; private set; }

        public Guid? SentByUserId { get; private set; }

        public DateTime? ReceivedAt { get; private set; }

        public Guid? ReceivedByUserId { get; private set; }

        /// <summary>
        /// İptalin işlem zamanı. Kapanmış transferin şube kutularına hangi süre boyunca ineceği bu zamana
        /// ve <see cref="ReceivedAt"/>'e bağlıdır; iptal zamanı kaydedilmemiş eski transferde null.
        /// </summary>
        public DateTime? CancelledAt { get; private set; }

        public string? Notes { get; private set; }

        public Guid? TenantId { get; private set; }

        public virtual ICollection<StockTransferLine> Lines { get; private set; }

        protected StockTransfer()
        {
            Lines = new List<StockTransferLine>();
        }

        public StockTransfer(
            Guid id,
            Guid sourceOrganizationUnitId,
            Guid destinationOrganizationUnitId,
            string transferNumber,
            string? notes = null
        ) : base(id)
        {
            if (sourceOrganizationUnitId == destinationOrganizationUnitId)
            {
                throw new BusinessException(InventoryErrorCodes.StockTransferSourceEqualsDestination);
            }

            SourceOrganizationUnitId = sourceOrganizationUnitId;
            DestinationOrganizationUnitId = destinationOrganizationUnitId;
            SetTransferNumber(transferNumber);
            Notes = notes;

            Status = StockTransferStatus.Draft;
            Lines = new List<StockTransferLine>();
        }

        public void SetTransferNumber(string transferNumber)
        {
            TransferNumber = Check.NotNullOrWhiteSpace(transferNumber, nameof(transferNumber), StockTransferConsts.MaxTransferNumberLength);
        }

        /// <summary>Yalnızca Taslak durumunda çağrılabilir - satırlar tek seferde, tamamı birlikte eklenir.</summary>
        public void AddLines(IEnumerable<(Guid IngredientDefinitionId, decimal SentQuantity, string UnitCode)> lines)
        {
            EnsureDraft();

            var lineList = lines.ToList();

            if (lineList.Count == 0)
            {
                throw new BusinessException(InventoryErrorCodes.StockTransferMustHaveAtLeastOneLine);
            }

            if (lineList.Any(l => l.SentQuantity <= 0))
            {
                throw new BusinessException(InventoryErrorCodes.StockTransferQuantityMustBePositive)
                    .WithData("Quantity", lineList.First(l => l.SentQuantity <= 0).SentQuantity);
            }

            if (lineList.Select(l => l.IngredientDefinitionId).Distinct().Count() != lineList.Count)
            {
                throw new BusinessException(InventoryErrorCodes.DuplicateIngredientDefinitionInStockTransfer);
            }

            foreach (var line in lineList)
            {
                Lines.Add(new StockTransferLine(line.IngredientDefinitionId, line.SentQuantity, line.UnitCode));
            }
        }

        /// <summary>
        /// Gönderim - durum geçişi ve satırlardaki maliyet dondurmasını (bkz. StockTransferLine.
        /// UnitCostAtSend) yönetir. Kaynak şubenin STOK düşümü AppService tarafında InventoryManager
        /// üzerinden ayrıca yapılır (bkz. StockCount.Approve ile aynı gerekçe - aggregate başka bir
        /// aggregate'e doğrudan erişmez).
        /// </summary>
        public void Send(Guid sentByUserId, DateTime sentAt, IReadOnlyDictionary<Guid, decimal> unitCostsAtSendByIngredientDefinitionId)
        {
            EnsureTransition(StockTransferStatus.Sent);

            foreach (var line in Lines)
            {
                line.SetUnitCostAtSend(unitCostsAtSendByIngredientDefinitionId[line.IngredientDefinitionId]);
            }

            Status = StockTransferStatus.Sent;
            SentAt = sentAt;
            SentByUserId = sentByUserId;
        }

        /// <summary>
        /// Hangi partiden ne kadar çekildiğini hesaplamak - bu ayrı bir adım olduğu için
        /// Send()'i TAKIBEN çagrılır. Send()'in kendisi yalnızca durum geçişi ve maliyet dondurmasından sorumludur.
        /// </summary>
        public void SetSourceBatchAllocations(IReadOnlyDictionary<Guid, List<StockBatchAllocationSnapshot>> allocationsByIngredientDefinitionId)
        {
            foreach (var line in Lines)
            {
                if (allocationsByIngredientDefinitionId.TryGetValue(line.IngredientDefinitionId, out var allocations))
                {
                    line.SetSourceBatchAllocations(allocations);
                }
            }
        }

        /// <summary>
        /// Teslim alma - tüm satırlar için TEK seferde işlenir. Hedef şubenin STOK artışı AppService tarafında ayrıca yapılır.
        /// </summary>
        public void Receive(Guid receivedByUserId, DateTime receivedAt, IReadOnlyDictionary<int, decimal> receivedQuantitiesByLineId)
        {
            EnsureTransition(StockTransferStatus.Received);

            foreach (var line in Lines)
            {
                if (!receivedQuantitiesByLineId.TryGetValue(line.Id, out var receivedQuantity))
                {
                    throw new BusinessException(InventoryErrorCodes.StockTransferReceivedQuantityRequiredForAllLines);
                }

                line.SetReceivedQuantity(receivedQuantity);
            }

            Status = StockTransferStatus.Received;
            ReceivedAt = receivedAt;
            ReceivedByUserId = receivedByUserId;
        }

        public void Cancel(DateTime cancelledAt)
        {
            EnsureTransition(StockTransferStatus.Cancelled);

            Status = StockTransferStatus.Cancelled;
            CancelledAt = cancelledAt;
        }

        private void EnsureDraft()
        {
            if (Status != StockTransferStatus.Draft)
            {
                throw new BusinessException(InventoryErrorCodes.StockTransferNotEditableInCurrentStatus)
                    .WithData("Status", Status);
            }
        }

        private void EnsureTransition(StockTransferStatus target)
        {
            if (!AllowedTransitions[Status].Contains(target))
            {
                throw new BusinessException(InventoryErrorCodes.InvalidStockTransferStatusTransition)
                    .WithData("CurrentStatus", Status)
                    .WithData("TargetStatus", target);
            }
        }
    }
}
