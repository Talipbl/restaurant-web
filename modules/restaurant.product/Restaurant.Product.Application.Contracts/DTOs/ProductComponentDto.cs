using System;
using System.ComponentModel.DataAnnotations;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Products.Dtos
{
    /// <summary>bkz. REST-184 - bir kombo/set menü varyantının (StockMode=Composite) bileşeni.</summary>
    public class ProductComponentDto : EntityDto<Guid>
    {
        public Guid ComponentProductVariantId { get; set; }

        /// <summary>Cross-module gösterim için (bkz. IProductsAppService.GetLookupAsync).</summary>
        public string ComponentProductVariantName { get; set; }

        public decimal Quantity { get; set; }

        /// <summary>Aktif şubedeki güncel birim maliyet; henüz hesaplanmadıysa null.</summary>
        public decimal? ComponentCost { get; set; }

        public string? CostCurrency { get; set; }
    }

    /// <summary>bkz. ProductVariantsAppService.SetComponentsAsync - TAM liste gönderilir, tam replace uygulanır (Recipe.SetOrganizationUnits İLE AYNI desen).</summary>
    public class SetProductComponentDto
    {
        [Required]
        public Guid ComponentProductVariantId { get; set; }

        [Range(0.0001, double.MaxValue)]
        public decimal Quantity { get; set; }
    }
}
