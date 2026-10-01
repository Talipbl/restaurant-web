using System;
using System.ComponentModel.DataAnnotations;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    /// <summary>Bir kombo/set menü varyantının (StockMode=Composite) bileşeni.</summary>
    public class ProductComponentDto : EntityDto<Guid>
    {
        public Guid ComponentProductVariantId { get; set; }

        public string ComponentProductVariantName { get; set; }

        public decimal Quantity { get; set; }

        /// <summary>Aktif şubedeki güncel birim maliyet; henüz hesaplanmadıysa null.</summary>
        public decimal? ComponentCost { get; set; }

        public string? CostCurrency { get; set; }
    }

    /// <summary>Tam liste gönderilir, tam replace uygulanır. Gönderilmeyen bileşenler silinir.</summary>
    public class SetProductComponentDto
    {
        [Required]
        public Guid ComponentProductVariantId { get; set; }

        [Range(0.0001, double.MaxValue)]
        public decimal Quantity { get; set; }
    }
}
