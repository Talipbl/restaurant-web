namespace Restaurant.Products.Dtos
{
    public class ProductSettingsDto
    {
        public decimal MinimumProfitMarginPercentage { get; set; }

        public string DefaultCurrency { get; set; }

        /// <summary>bkz. REST-181 - Product.TaxRate ve ProductCategory.TaxRate ikisi de boşsa kullanılan varsayılan KDV oranı.</summary>
        public decimal DefaultTaxRatePercentage { get; set; }
    }
}
