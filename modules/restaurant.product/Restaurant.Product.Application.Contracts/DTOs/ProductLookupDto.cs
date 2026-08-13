using Restaurant.Products.Enums;
using System;

namespace Restaurant.Products.Dtos
{
    public class ProductLookupDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public string Code { get; set; }
        public decimal Price { get; set; }

        /// <summary>bkz. REST-200/201 - Order UI'ının mutfağı atlayıp doğrudan teslim seçeneğini göstermesi için.</summary>
        public ProductStockMode StockMode { get; set; }
    }
}
