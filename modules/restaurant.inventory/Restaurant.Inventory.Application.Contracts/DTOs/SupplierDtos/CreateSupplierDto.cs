using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.SupplierDtos
{
    public class CreateSupplierDto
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
        /// Örn: SUP-001
        /// </summary>
        [Required]
        [StringLength(SupplierConsts.MaxCodeLength)]
        public string Code { get; set; }

        /// <summary>
        /// Açıklama
        /// </summary>
        [StringLength(SupplierConsts.MaxDescriptionLength)]
        public string? Description { get; set; }

        /// <summary>
        /// Vergi Dairesi
        /// </summary>
        [StringLength(SupplierConsts.MaxTaxOfficeLength)]
        public string? TaxOffice { get; set; }

        /// <summary>
        /// Yetkili kişi / iletişim kişisi
        /// </summary>
        [StringLength(SupplierConsts.MaxContactPersonLength)]
        public string? ContactPerson { get; set; }

        /// <summary>
        /// Telefon
        /// </summary>
        [StringLength(SupplierConsts.MaxPhoneNumberLength)]
        public string? PhoneNumber { get; set; }

        /// <summary>
        /// E-posta
        /// </summary>
        [StringLength(SupplierConsts.MaxEmailLength)]
        public string? Email { get; set; }

        /// <summary>
        /// Adres
        /// </summary>
        [StringLength(SupplierConsts.MaxAddressLength)]
        public string? Address { get; set; }
    }
}
