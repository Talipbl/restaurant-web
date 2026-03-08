using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    public class GetProductListDto : PagedAndSortedResultRequestDto
    {
        public Guid? CategoryId { get; set; }
        public bool? IsActive { get; set; }
        public bool? IsAvailableInMenu { get; set; }
        public string Filter { get; set; }
    }
}
