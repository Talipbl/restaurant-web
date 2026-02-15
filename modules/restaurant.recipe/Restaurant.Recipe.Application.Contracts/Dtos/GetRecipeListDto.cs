using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Recipe.Dtos
{
    public class GetRecipeListDto : PagedAndSortedResultRequestDto
    {
        public Guid? ProductId { get; set; }
        public bool? IsActive { get; set; }
        public string Filter { get; set; }
    }
}
