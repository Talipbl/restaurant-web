namespace Restaurant.Shared.Enums
{
    /// <summary>
    /// bkz. REST-180 - Order.ServiceType'tan (teslimat biçimi) TAMAMEN bağımsız, ORTOGONAL bir
    /// kavram: hangi SATIŞ PLATFORMU üzerinden satıldığı. "Paket servis" hem telefonla doğrudan hem
    /// aracı platform üzerinden olabilir - ikisi aynı ServiceType.Takeaway ama farklı fiyat gerektirir
    /// (aracı platform komisyonu fiyata yansıtılır - bkz. ProductVariantPrice). REST-184 (menü) ve
    /// REST-185'in (kampanya) kanal kapsamı da AYNI enum'u kullanır - ayrı bir liste türetilmez.
    /// </summary>
    public enum SalesChannel
    {
        InStore = 1,       // Salon/yerinde
        Phone = 2,         // Telefon/doğrudan paket servis
        OnlinePlatform = 3 // Yemeksepeti/Getir/Trendyol Yemek gibi aracı platformlar
    }
}
