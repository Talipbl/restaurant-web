namespace Restaurant.Inventory.Dtos.StockCountDtos
{
    /// <summary>
    /// Quantity null geçilirse satır "sayılmadı" durumuna geri döner.
    /// Quantity doluysa UnitCode zorunludur; değer base unit'e çevrilerek saklanır.
    /// </summary>
    public class SetStockCountLineActualQuantityDto
    {
        public decimal? Quantity { get; set; }

        public string? UnitCode { get; set; }
    }
}
