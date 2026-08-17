using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Products.Dtos
{
    /// <summary>bkz. REST-180 - upsert: aynı (varyant sözleşmesindeki productVariantId + bu ikisi) anahtarla ikinci çağrı var olan fiyatı günceller, yeni satır AÇMAZ.</summary>
    public class CreateOrUpdateProductVariantPriceDto
    {
        [Required]
        public Guid OrganizationUnitId { get; set; }

        /// <summary>
        /// Restaurant.Shared.Enums.SalesChannel enum değeri (InStore=1, Phone=2, OnlinePlatform=3) -
        /// boş bırakılırsa bu şubedeki TÜM kanallar için geçerli olur.
        /// </summary>
        public int? SalesChannel { get; set; }

        [Required]
        [Range(0, double.MaxValue)]
        public decimal Price { get; set; }
    }
}
