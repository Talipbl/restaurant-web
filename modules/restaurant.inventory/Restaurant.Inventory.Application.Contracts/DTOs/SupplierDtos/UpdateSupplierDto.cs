using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.SupplierDtos
{
    public class UpdateSupplierDto
    {
        /// <summary>
        /// Tedarikçi ünvanı
        /// </summary>
        [Required]
        [StringLength(SupplierConsts.MaxTitleLength)]
        public string Title { get; set; }

        /// <summary>
        /// Vergi No / TC Kimlik No
        /// </summary>
        [Required]
        [StringLength(SupplierConsts.IdentityNumberLength)]
        public string IdentityNumber { get; set; }

        /// <summary>
        /// Tedarikçi kodu
        /// </summary>
        [Required]
        [StringLength(SupplierConsts.MaxCodeLength)]
        public string Code { get; set; }

        /// <summary>
        /// Açıklama
        /// </summary>
        public string? Description { get; set; }

        /// <summary>
        /// Aktif/Pasif durumu
        /// </summary>
        public bool IsActive { get; set; }
    }
}
