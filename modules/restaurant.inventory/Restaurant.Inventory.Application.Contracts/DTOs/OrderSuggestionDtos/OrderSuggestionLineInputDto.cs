using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.OrderSuggestionDtos
{
    /// <summary>
    /// Kullanıcının onayladığı tek bir öneri satırı.
    /// Aynı tedarikçiye ait satırlar aynı taslak siparişte gruplanır.
    /// </summary>
    public class OrderSuggestionLineInputDto
    {
        [Required]
        public Guid IngredientDefinitionId { get; set; }

        [Required]
        public Guid SupplierId { get; set; }

        [Range(0.0001, double.MaxValue)]
        public decimal Quantity { get; set; }

        [Required]
        public string PurchaseUnitCode { get; set; }

        [Range(0, double.MaxValue)]
        public decimal UnitPrice { get; set; }

        [Range(0, 100)]
        public decimal TaxRate { get; set; }

        [Required]
        public string Currency { get; set; }
    }
}
