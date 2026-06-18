using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    public class GetProductCategoryListInput : PagedAndSortedResultRequestDto
    {
        public Guid? ParentCategoryId { get; set; }
        public bool? IsActive { get; set; }
        public string? Filter { get; set; }
    }
}
