using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.DTOs.SupplierDtos
{
    public class GetSupplierListDto : PagedAndSortedResultRequestDto
    {
        /// <summary>
        /// Genel arama
        /// </summary>
        public string? Filter { get; set; }

        /// <summary>
        /// Kod filtresi
        /// </summary>
        public string? Code { get; set; }

        /// <summary>
        /// Ünvan filtresi
        /// </summary>
        public string? Title { get; set; }

        /// <summary>
        /// VKN/TCKN filtresi
        /// </summary>
        public string? IdentityNumber { get; set; }

        /// <summary>
        /// Aktif/Pasif filtresi
        /// </summary>
        public bool? IsActive { get; set; }
    }
}
