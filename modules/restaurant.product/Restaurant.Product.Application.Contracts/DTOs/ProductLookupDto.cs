using Restaurant.Products.Enums;
using System;

namespace Restaurant.Products.Dtos
{
    /// <summary>
    /// bkz. REST-203 - artık Product değil, ProductVariant seviyesinde (Id = ProductVariant.Id) -
    /// Order.AddLine ve Recipe.OutputProductVariantId'nin ihtiyaç duyduğu asıl "satılabilir birim"
    /// kimliği bu. Name, tek varyantlı ürünlerde sahibi Product'ın adıyla AYNIDIR (varyant kavramı
    /// kullanıcı için görünmez kalır); çok varyantlı üründe "ÜrünAdı - VaryantAdı" biçimindedir.
    /// </summary>
    public class ProductLookupDto
    {
        public Guid Id { get; set; }
        public Guid ProductId { get; set; }
        public string Name { get; set; }
        public string Code { get; set; }
        public decimal Price { get; set; }

        /// <summary>bkz. REST-200/201 - Order UI'ının mutfağı atlayıp doğrudan teslim seçeneğini göstermesi için.</summary>
        public ProductStockMode StockMode { get; set; }
    }
}
