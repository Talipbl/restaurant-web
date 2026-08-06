using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos
{
    public class UpdateInventorySettingsDto
    {
        public bool AllowNegativeStock { get; set; }

        [Range(0, 100)]
        public decimal DefaultWasteRate { get; set; }

        public bool RejectSaleWithoutRecipe { get; set; }

        [Range(0, 1000)]
        public decimal PriceDeviationWarningThreshold { get; set; }
    }
}
