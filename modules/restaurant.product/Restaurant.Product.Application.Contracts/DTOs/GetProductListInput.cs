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
        /// <summary>Restaurant.Shared.Enums.SalesChannel değeri; doluysa fiyat bu kanal için çözülür.</summary>
        public int? SalesChannel { get; set; }
        public string Filter { get; set; }
    }
}
