using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    public class GetProductListInput : PagedAndSortedResultRequestDto
    {
        public List<Guid> CategoryIds { get; set; }
        public bool? IsActive { get; set; }
        public bool? IsAvailableInMenu { get; set; }
        public string Filter { get; set; }
    }
}
