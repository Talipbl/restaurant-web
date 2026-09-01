namespace Restaurant.Shared.Enums
{
    /// <summary>
    /// Satışın hangi kanal üzerinden yapıldığını belirtir.
    /// Teslimat biçiminden bağımsızdır.
    /// </summary>
    public enum SalesChannel
    {
        InStore = 1,       // Salon/yerinde
        Phone = 2,         // Telefon/doğrudan paket servis
        OnlinePlatform = 3 // Yemeksepeti/Getir/Trendyol Yemek gibi aracı platformlar
    }
}
