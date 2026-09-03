using Restaurant.Products.Constants;
using Restaurant.Products.Enums;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Products.Dtos
{
    /// <summary>bkz. REST-282 - barkod ekleme/güncelleme girdisi.</summary>
    public class CreateOrUpdateProductBarcodeDto
    {
        [Required]
        [StringLength(ProductBarcodeConsts.MaxValueLength)]
        public string Value { get; set; }

        /// <summary>
        /// Boş bırakılırsa değerden çıkarılır (8/12/13 haneli sayısal değerler sırasıyla EAN-8/
        /// UPC-A/EAN-13, diğerleri Internal). Yalnızca serbest sembolojiyi (Code128) açıkça
        /// belirtmek gerektiğinde doldurulur - veriye bakarak Internal'dan ayırt edilemez.
        /// </summary>
        public BarcodeType? Type { get; set; }

        /// <summary>Bu barkod okutulduğunda sepete eklenecek adet; tekil satış barkodunda 1.</summary>
        [Range(0.0001, double.MaxValue)]
        public decimal UnitMultiplier { get; set; } = 1m;

        /// <summary>İşaretlenirse varyantın diğer barkodlarının asıl işareti temizlenir.</summary>
        public bool IsPrimary { get; set; }
    }
}
