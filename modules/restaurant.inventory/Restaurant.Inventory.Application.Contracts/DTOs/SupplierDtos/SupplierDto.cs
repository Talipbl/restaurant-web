using System;
using System.Text;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos.SupplierDtos
{
    public class SupplierDto : EntityDto<Guid>
    {
        /// <summary>
        /// Tedarikçi ünvanı
        /// </summary>
        public string Title { get; set; }

        /// <summary>
        /// Vergi No / TCKN
        /// </summary>
        public string IdentityNumber { get; set; }

        /// <summary>
        /// Tedarikçi kodu
        /// </summary>
        public string Code { get; set; }

        /// <summary>
        /// Açıklama
        /// </summary>
        public string? Description { get; set; }

        /// <summary>
        /// Vergi Dairesi
        /// </summary>
        public string? TaxOffice { get; set; }

        /// <summary>
        /// Yetkili kişi / iletişim kişisi
        /// </summary>
        public string? ContactPerson { get; set; }

        /// <summary>
        /// Telefon
        /// </summary>
        public string? PhoneNumber { get; set; }

        /// <summary>
        /// E-posta
        /// </summary>
        public string? Email { get; set; }

        /// <summary>
        /// Adres
        /// </summary>
        public string? Address { get; set; }

        /// <summary>
        /// Aktif/Pasif
        /// </summary>
        public bool IsActive { get; set; }

        /// <summary>
        /// Bu tedarikçiye bağlı ürün sayısı
        /// </summary>
        public int IngredientCount { get; set; }

        /// <summary>
        /// Oluşturulma tarihi
        /// </summary>
        public DateTime CreationTime { get; set; }
    }
}
