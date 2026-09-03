using Restaurant.Products.Enums;
using System;

namespace Restaurant.Products.Dtos
{
    /// <summary>
    /// bkz. REST-282 - barkod okutulduğunda POS'un sepete satır eklemek için ihtiyaç duyduğu her şey.
    /// ProductLookupDto ile AYNI kimlik sözleşmesi (Id = ProductVariant.Id) - üstüne, o barkodun
    /// getirdiği <see cref="Quantity"/> eklenir.
    /// </summary>
    public class BarcodeLookupResultDto
    {
        public Guid ProductVariantId { get; set; }

        public Guid ProductId { get; set; }

        /// <summary>Tek varyantlı üründe ürünün adı, çok varyantlıda "ÜrünAdı - VaryantAdı".</summary>
        public string Name { get; set; }

        public string Code { get; set; }

        public decimal Price { get; set; }

        public string Unit { get; set; }

        public ProductStockMode StockMode { get; set; }

        /// <summary>Barkodun UnitMultiplier'ı; varyant koduna düşülen aramada 1.</summary>
        public decimal Quantity { get; set; }

        /// <summary>Eşleşme barkod üzerinden mi kuruldu (false ise ProductVariant.Code fallback'i).</summary>
        public bool MatchedByBarcode { get; set; }
    }
}
