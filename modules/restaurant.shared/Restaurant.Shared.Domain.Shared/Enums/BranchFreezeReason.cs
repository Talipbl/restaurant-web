namespace Restaurant.Shared.Enums
{
    /// <summary>
    /// bkz. REST-207 - bir şubenin stok etkili işlemlere neden kapatıldığı (BranchOperationState).
    /// Şimdilik yalnızca envanter sayımı (REST-146/208) bu bayrağı kullanıyor; Maintenance ve
    /// TemporaryClosure ileride aynı entity/guard altyapısını tekrar kullanacak şekilde ayrılmıştır.
    /// </summary>
    public enum BranchFreezeReason
    {
        StockCount = 1
        // İleride: Maintenance = 2, TemporaryClosure = 3
    }
}
