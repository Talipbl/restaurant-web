using System;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// StockTransfer gönderiminde hangi parti(ler)den ne kadar çekildiğini saklayan donmuş bilgidir.
    /// </summary>
    public class StockBatchAllocationSnapshot
    {
        public string? BatchNumber { get; set; }

        public DateTime? ExpirationDate { get; set; }

        /// <summary>BaseUnit cinsinden, gönderim anında bu partiden çekilen miktar.</summary>
        public decimal Quantity { get; set; }
    }
}
