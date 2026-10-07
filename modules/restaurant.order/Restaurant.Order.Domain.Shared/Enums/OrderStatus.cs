namespace Restaurant.Order
{
    /// <summary>
    /// Sipariş bazında türetilmiş durum (bkz. Order.Status - elle set edilemez,
    /// OrderLine.Status'lardan ve ödeme durumundan hesaplanır). Asıl yaşam döngüsü
    /// OrderLineStatus'ta tutulur.
    /// </summary>
    public enum OrderStatus
    {
        Open = 1,       // Açık
        Closed = 2,     // Kapalı
        Cancelled = 3   // İptal
    }
}
