namespace Restaurant.Order
{
    public enum OrderStatus
    {
        Open = 1,       // Açık
        Preparing = 2,  // Hazırlanıyor
        Delivered = 3,  // Teslim Edildi
        Closed = 4,     // Kapalı
        Cancelled = 5   // İptal
    }
}
