namespace Restaurant.Inventory.Dtos.InventorySettingsDtos
{
    public class InventorySettingsDto
    {
        public bool AllowNegativeStock { get; set; }

        public decimal DefaultWasteRate { get; set; }

        public bool RejectSaleWithoutRecipe { get; set; }

        public decimal PriceDeviationWarningThreshold { get; set; }

        public int ConsumptionLookbackDays { get; set; }

        public int SafetyStockDays { get; set; }

        public int DefaultLeadTimeDays { get; set; }

        public int ExpirationWarningDays { get; set; }
    }
}
