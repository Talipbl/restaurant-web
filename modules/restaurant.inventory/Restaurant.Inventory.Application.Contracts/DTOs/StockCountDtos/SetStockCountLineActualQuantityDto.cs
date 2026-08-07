namespace Restaurant.Inventory.Dtos.StockCountDtos
{
    /// <summary>
    /// Quantity null geçilirse satır bilerek "sayılmadı" durumuna geri döner (düzeltme senaryosu).
    /// Quantity doluysa UnitCode zorunludur; alternatif birimde giriş base unit'e çevrilerek
    /// saklanır (bkz. REST-166).
    /// </summary>
    public class SetStockCountLineActualQuantityDto
    {
        public decimal? Quantity { get; set; }

        public string? UnitCode { get; set; }
    }
}
