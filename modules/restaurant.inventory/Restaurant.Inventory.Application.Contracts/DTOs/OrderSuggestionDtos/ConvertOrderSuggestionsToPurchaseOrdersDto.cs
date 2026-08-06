using System.Collections.Generic;

namespace Restaurant.Inventory.Dtos.OrderSuggestionDtos
{
    public class ConvertOrderSuggestionsToPurchaseOrdersDto
    {
        public List<OrderSuggestionLineInputDto> Lines { get; set; } = new();
    }
}
