using System;
using Microsoft.EntityFrameworkCore;
using Volo.Abp;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// StockTransfer'ın owned koleksiyonu (bkz. StockCountLine - aynı desen). IngredientDefinitionId
    /// taşır, Ingredient.Id DEĞİL - aynı tanım kaynak ve hedef şubede iki farklı Ingredient (stok)
    /// kaydına karşılık gelir (bkz. REST-171).
    /// </summary>
    [Owned]
    public class StockTransferLine
    {
        public int Id { get; private set; }

        public Guid IngredientDefinitionId { get; private set; }

        public decimal SentQuantity { get; private set; }

        /// <summary>Teslim alınana kadar null - "yolda" durumunu temsil eder.</summary>
        public decimal? ReceivedQuantity { get; private set; }

        public string UnitCode { get; private set; }

        /// <summary>
        /// Kaynak şubenin GÖNDERİM anındaki (Send() çağrıldığı andaki) UnitCost'u - maliyet taşıma
        /// için (bkz. REST-172). Taslak durumunda henüz bilinmediğinden 0'dır, Send() ile set edilir.
        /// </summary>
        public decimal UnitCostAtSend { get; private set; }

        private StockTransferLine() { }

        internal StockTransferLine(Guid ingredientDefinitionId, decimal sentQuantity, string unitCode)
        {
            IngredientDefinitionId = ingredientDefinitionId;
            SentQuantity = sentQuantity;
            UnitCode = unitCode;
            UnitCostAtSend = 0;
        }

        internal void SetUnitCostAtSend(decimal unitCostAtSend)
        {
            UnitCostAtSend = unitCostAtSend;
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

        /// <summary>Teslim alınana kadar null. Gönderilenden az teslim alınırsa transfer kaybı (bkz. REST-172).</summary>
        public decimal? TransferLossQuantity => ReceivedQuantity.HasValue ? SentQuantity - ReceivedQuantity.Value : null;

        /// <summary>Kayıp, kaynağın gönderim anındaki maliyetiyle değerlenir - StockCountLine.DifferenceAmount ile aynı yuvarlama kuralı.</summary>
        public decimal? TransferLossAmount => TransferLossQuantity.HasValue
            ? Math.Round(TransferLossQuantity.Value * UnitCostAtSend, 2, MidpointRounding.AwayFromZero)
            : null;
    }
}
