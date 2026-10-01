using Restaurant.Products.Enums;
using System;

namespace Restaurant.Products.Dtos
{
    /// <summary>
    /// Ürün caryant seviyesinde lookup için kullanılan DTO.
    /// </summary>
    public class ProductLookupDto
    {
        public Guid Id { get; set; }
        public Guid ProductId { get; set; }
        public string Name { get; set; }
        public string Code { get; set; }
        public decimal Price { get; set; }
        public ProductStockMode StockMode { get; set; }
    }
}
