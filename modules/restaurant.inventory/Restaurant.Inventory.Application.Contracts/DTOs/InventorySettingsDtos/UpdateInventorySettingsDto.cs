using System.ComponentModel.DataAnnotations;

namespace Restaurant.Inventory.Dtos.InventorySettingsDtos
{
    public class UpdateInventorySettingsDto
    {
        public bool AllowNegativeStock { get; set; }

        [Range(0, 100)]
        public decimal DefaultWasteRate { get; set; }

        public bool RejectSaleWithoutRecipe { get; set; }

        [Range(0, 1000)]
        public decimal PriceDeviationWarningThreshold { get; set; }

        [Range(1, 365)]
        public int ConsumptionLookbackDays { get; set; }

        [Range(0, 90)]
        public int SafetyStockDays { get; set; }

        [Range(0, 365)]
        public int DefaultLeadTimeDays { get; set; }

        [Range(0, 365)]
        public int ExpirationWarningDays { get; set; }
    }
}
