namespace Restaurant.Products.Dtos
{
    public class ProductSettingsDto
    {
        public decimal MinimumProfitMarginPercentage { get; set; }

        public string DefaultCurrency { get; set; }

        public decimal DefaultTaxRatePercentage { get; set; }
    }
}
