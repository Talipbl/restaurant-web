using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// StockTransfer's owned koleksiyonu. IngredientDefinitionId tasır, Ingredient.Id DEĞİL -
    /// aynı tanım kaynak ve hedef şubede iki farklı Ingredient (stok) kaydına karsılık gelir.
    /// </summary>
    [Owned]
    public class StockTransferLine
    {
        public int Id { get; private set; }

        /// <summary>
        /// Satırın her veritabanında aynı kalan kimliği. <see cref="Id"/> her veritabanında ayrı
        /// üretilir; kutuda yazılan satır bulutta bu anahtarla bulunur. Satır oluşturulurken bir kez
        /// üretilir ve değişmez.
        /// </summary>
        public Guid LineKey { get; private set; }

        public Guid IngredientDefinitionId { get; private set; }

        public decimal SentQuantity { get; private set; }

        /// <summary>Teslim alınana kadar null - "yolda" durumunu temsil eder.</summary>
        public decimal? ReceivedQuantity { get; private set; }

        public string UnitCode { get; private set; }

        /// <summary>
        /// Kaynak şubenin GÖNDERİM anındaki (Send() cagrildigi andaki) UnitCost'u - maliyet taşıma için.
        /// Taslak durumunda henuz bilinmediginden 0'dır, Send() ile set edilir.
        /// </summary>
        public decimal UnitCostAtSend { get; private set; }

        /// <summary>StockBatchAllocationSnapshot listesinin JSON serileştirmesi. Doğrudan kullanmayın, bkz. SourceBatchAllocations.</summary>
        public string? SourceBatchAllocationsJson { get; private set; }

        /// <summary>Gönderim anında hangi parti(ler)den ne kadar çekildiği - bkz. StockBatchAllocationSnapshot. Bu özellik eklenmeden ÖNCEki transferlerde boş liste.</summary>
        [NotMapped]
        public IReadOnlyList<StockBatchAllocationSnapshot> SourceBatchAllocations =>
            string.IsNullOrEmpty(SourceBatchAllocationsJson)
                ? Array.Empty<StockBatchAllocationSnapshot>()
                : JsonSerializer.Deserialize<List<StockBatchAllocationSnapshot>>(SourceBatchAllocationsJson)!;

        private StockTransferLine() { }

        internal StockTransferLine(Guid ingredientDefinitionId, decimal sentQuantity, string unitCode)
        {
            LineKey = Guid.NewGuid();
            IngredientDefinitionId = ingredientDefinitionId;
            SentQuantity = sentQuantity;
            UnitCode = unitCode;
            UnitCostAtSend = 0;
        }

        internal void SetUnitCostAtSend(decimal unitCostAtSend)
        {
            UnitCostAtSend = unitCostAtSend;
        }

        internal void SetSourceBatchAllocations(IReadOnlyList<StockBatchAllocationSnapshot> allocations)
        {
            SourceBatchAllocationsJson = allocations.Count == 0 ? null : JsonSerializer.Serialize(allocations);
        }

        internal void SetReceivedQuantity(decimal receivedQuantity)
        {
            if (receivedQuantity < 0)
            {
                throw new BusinessException(InventoryErrorCodes.StockTransferReceivedQuantityCannotBeNegative)
                    .WithData("ReceivedQuantity", receivedQuantity);
            }

            if (receivedQuantity > SentQuantity)
            {
                throw new BusinessException(InventoryErrorCodes.StockTransferReceivedQuantityExceedsSent)
                    .WithData("ReceivedQuantity", receivedQuantity)
                    .WithData("SentQuantity", SentQuantity);
            }

            ReceivedQuantity = receivedQuantity;
        }

        /// <summary>Teslim alınana kadar null. Gönderilenden az teslim alınırsa transfer kaybı.</summary>
        public decimal? TransferLossQuantity => ReceivedQuantity.HasValue ? SentQuantity - ReceivedQuantity.Value : null;

        /// <summary>Kayıp, kaynağın gönderim anındaki maliyetiyle değerlenir - StockCountLine.DifferenceAmount ile aynı yuvarlama kuralı.</summary>
        public decimal? TransferLossAmount => TransferLossQuantity.HasValue
            ? Math.Round(TransferLossQuantity.Value * UnitCostAtSend, 2, MidpointRounding.AwayFromZero)
            : null;
    }
}
