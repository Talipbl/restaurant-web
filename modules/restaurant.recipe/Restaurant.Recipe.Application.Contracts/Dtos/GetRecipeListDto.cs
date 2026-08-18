using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Recipes.Dtos
{
    public class GetRecipeListDto : PagedAndSortedResultRequestDto
    {
        public Guid? ProductVariantId { get; set; }
        public bool? IsActive { get; set; }
        public string Filter { get; set; }

        /// <summary>
        /// Verilirse "bu şubede kullanılabilir" reçeteler döner: tenant geneli (OrganizationUnitId
        /// null olan) + tam olarak bu şubeye özel olanlar. Verilmezse tüm reçeteler (kapsamdan
        /// bağımsız) döner.
        /// </summary>
        public Guid? OrganizationUnitId { get; set; }
    }
}
