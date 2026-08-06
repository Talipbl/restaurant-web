namespace Restaurant.Inventory.Dtos
{
    public class InventorySettingsDto
    {
        public bool AllowNegativeStock { get; set; }

        public decimal DefaultWasteRate { get; set; }

        public bool RejectSaleWithoutRecipe { get; set; }

        public decimal PriceDeviationWarningThreshold { get; set; }
    }
}
