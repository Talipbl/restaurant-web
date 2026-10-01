using System;

namespace Restaurant.Inventory.Dtos.SupplierIngredientDtos
{
    /// <summary>
    /// Bir malzeme tanımı için, farklı tedarikçilerin güncel fiyatlarının karşılaştırılabilir hali.
    /// Farklı alış birimleri (ör. 25 kg çuval vs 1 kg) NormalizedPricePerBaseUnit ile kıyaslanabilir
    /// hale getirilir.
    /// </summary>
    public class IngredientSupplierPriceComparisonDto
    {
        public Guid SupplierIngredientId { get; set; }

        public Guid SupplierId { get; set; }

        public string SupplierTitle { get; set; }

        /// <summary>
        /// Alış birimi başına fiyat, KDV hariç.
        /// </summary>
        public decimal UnitPrice { get; set; }

        public decimal TaxRate { get; set; }

        public string Currency { get; set; }

        public string PurchaseUnitCode { get; set; }

        public string BaseUnitCode { get; set; }

        /// <summary>
        /// UnitPrice / (1 PurchaseUnitCode'un BaseUnit cinsinden karşılığı) - farklı alış
        /// birimlerinin doğrudan karşılaştırılmasını sağlar.
        /// </summary>
        public decimal NormalizedPricePerBaseUnit { get; set; }

        public decimal? MinimumOrderQuantity { get; set; }

        public int? LeadTimeDays { get; set; }

        public DateTime ValidFrom { get; set; }

        public DateTime? ValidTo { get; set; }
    }
}
