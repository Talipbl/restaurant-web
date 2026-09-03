using Restaurant.Products.Enums;
using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    /// <summary>bkz. REST-282 - bir ürün varyantına tanımlı barkod.</summary>
    public class ProductBarcodeDto : EntityDto<Guid>
    {
        public Guid ProductVariantId { get; set; }

        /// <summary>Kullanıcının girdiği hâl - ekranda bu gösterilir.</summary>
        public string Value { get; set; }

        /// <summary>Arama/benzersizlik anahtarı; UPC-A ve EAN-13 yazılışları burada AYNI değere düşer.</summary>
        public string NormalizedValue { get; set; }

        public BarcodeType Type { get; set; }

        /// <summary>Bu barkod okutulduğunda sepete eklenecek adet (koli barkodunda koli içi adet).</summary>
        public decimal UnitMultiplier { get; set; }

        public bool IsPrimary { get; set; }

        public bool IsActive { get; set; }
    }
}
