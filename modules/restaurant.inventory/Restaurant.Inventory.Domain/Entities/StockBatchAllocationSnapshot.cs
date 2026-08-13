using System;

namespace Restaurant.Inventory.Entities
{
    /// <summary>
    /// bkz. REST-176 - bir StockTransfer satırının GÖNDERİM anında (Send) hangi parti(ler)den ne
    /// kadar çekildiğinin donmuş görüntüsü. Send/Receive ayrı UOW'larda (hatta ayrı günlerde)
    /// olabildiğinden (bkz. StockTransfer sınıf dokümanı), bu bilgi StockTransferLine üzerinde
    /// JSON olarak taşınır - Receive() partiyi AYNI SKT ile hedef şubede yeniden açabilsin diye
    /// (kabul kriteri: "transferde parti hedef şubeye taşınır").
    /// </summary>
    public class StockBatchAllocationSnapshot
    {
        public string? BatchNumber { get; set; }

        public DateTime? ExpirationDate { get; set; }

        /// <summary>BaseUnit cinsinden, gönderim anında bu partiden çekilen miktar.</summary>
        public decimal Quantity { get; set; }
    }
}
