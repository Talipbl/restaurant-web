namespace Restaurant.Order
{
    /// <summary>
    /// Zayi (Waste) işaretlemesinde zorunlu sebep (bkz. REST-111/194). Other seçilirse
    /// OrderLine.WasteReasonNote serbest metin alanı da zorunlu hale gelir.
    /// </summary>
    public enum WasteReason
    {
        Dropped = 1,           // Düşürüldü
        WrongOrder = 2,        // Yanlış sipariş
        CustomerReturn = 3,    // Müşteri iadesi
        CookingError = 4,      // Pişirme hatası
        ExpiredOrSpoiled = 5,  // Son kullanma / bozulma
        Other = 6              // Diğer - WasteReasonNote zorunlu
    }
}
