namespace Restaurant.Inventory.DTOs
{
    public class InventorySettingsDto
    {
        public bool AllowNegativeStock { get; set; }

        public decimal DefaultWasteRate { get; set; }

        public bool RejectSaleWithoutRecipe { get; set; }
    }
}
