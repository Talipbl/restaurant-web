using System;
using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.OrderSuggestionDtos
{
    /// <summary>
    /// Kullanıcının onayladığı (gerekirse tedarikçi/fiyatını değiştirdiği) tek bir öneri satırı -
    /// bkz. REST-163 "kullanıcı [tedarikçi seçimini] değiştirebilir". Aynı SupplierId'ye sahip
    /// satırlar tek bir taslak PurchaseOrder'da gruplanır (bkz. OrderSuggestionAppService.ConvertToPurchaseOrdersAsync).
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
