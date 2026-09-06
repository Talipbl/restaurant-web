using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos.StockTransactionDtos
{
    public class GetStockTransactionListDto : PagedAndSortedResultRequestDto
    {
        public Guid? IngredientId { get; set; }
        public int? Type { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
    }
}
