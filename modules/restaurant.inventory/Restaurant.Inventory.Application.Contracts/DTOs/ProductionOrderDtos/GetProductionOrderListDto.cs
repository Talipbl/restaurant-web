using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos.ProductionOrderDtos
{
    public class GetProductionOrderListDto : PagedAndSortedResultRequestDto
    {
        public Guid? RecipeId { get; set; }

        public DateTime? FromDate { get; set; }

        public DateTime? ToDate { get; set; }
    }
}
