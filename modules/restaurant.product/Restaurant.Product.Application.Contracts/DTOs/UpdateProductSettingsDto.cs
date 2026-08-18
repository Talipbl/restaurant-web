using System.ComponentModel.DataAnnotations;

namespace Restaurant.Products.Dtos
{
    public class UpdateProductSettingsDto
    {
        [Range(0, 1000)]
        public decimal MinimumProfitMarginPercentage { get; set; }

        [Required]
        [StringLength(3)]
        public string DefaultCurrency { get; set; }

        [Range(0, 100)]
        public decimal DefaultTaxRatePercentage { get; set; }
    }
}
