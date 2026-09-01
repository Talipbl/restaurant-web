namespace Restaurant.Shared.Enums
{
    /// <summary>
    /// Bir şubenin stok etkili işlemlere neden kapatıldığını belirtir.
    /// </summary>
    public enum BranchFreezeReason
    {
        StockCount = 1,
        Maintenance = 2,
        TemporaryClosure = 3
    }
}
