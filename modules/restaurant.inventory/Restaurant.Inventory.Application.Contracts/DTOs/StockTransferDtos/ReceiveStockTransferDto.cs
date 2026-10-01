using System.Collections.Generic;

namespace Restaurant.Inventory.Dtos.StockTransferDtos
{
    public class ReceiveStockTransferDto
    {
        // Bilerek [MinLength] YOK - StockTransferReceivedQuantityRequiredForAllLines domain kuralı
        // bir BusinessException olarak kalsın diye (bkz. CreateStockTransferDto ile aynı gerekçe).
        public List<ReceiveStockTransferLineDto> Lines { get; set; } = new();
    }
}
