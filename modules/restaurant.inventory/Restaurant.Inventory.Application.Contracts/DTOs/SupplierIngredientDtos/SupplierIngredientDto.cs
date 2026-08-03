using System;
using Volo.Abp.Application.Dtos;

namespace Restaurant.Inventory.Dtos.SupplierIngredientDtos
{
    /// <summary>
    /// Bir tedarikçinin bir malzeme için verdiği fiyat kaydı (fiyat listesi satırı).
    /// </summary>
    public class SupplierIngredientDto : EntityDto<Guid>
    {
        public Guid SupplierId { get; set; }

        public string SupplierTitle { get; set; }

        public Guid IngredientDefinitionId { get; set; }

        public string IngredientName { get; set; }

        public string IngredientCode { get; set; }

        public string BaseUnitCode { get; set; }

        /// <summary>
        /// Alış birimi başına fiyat, KDV hariç.
        /// </summary>
        public decimal UnitPrice { get; set; }

        public decimal TaxRate { get; set; }

        public string Currency { get; set; }

        public string PurchaseUnitCode { get; set; }

        public DateTime ValidFrom { get; set; }

        public DateTime? ValidTo { get; set; }

        public decimal? MinimumOrderQuantity { get; set; }

        public int? LeadTimeDays { get; set; }

        public bool IsActive { get; set; }

        public DateTime CreationTime { get; set; }
    }
}
