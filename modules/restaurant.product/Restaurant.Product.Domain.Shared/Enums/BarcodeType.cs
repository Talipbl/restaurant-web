namespace Restaurant.Products.Enums
{
    /// <summary>
    /// bkz. REST-282 - bir barkodun sembolojisi. Tür yalnızca doğrulama kuralını belirler:
    /// Ean8/UpcA/Ean13 sabit uzunluklu ve kontrol haneli GTIN türleridir; Code128 ve Internal
    /// serbest metindir ve kontrol hanesi DOĞRULANMAZ (Code128'in kontrol karakteri sembolün
    /// içindedir, okuyucu decode ederken harcar - veriye hiç ulaşmaz, dolayısıyla doğrulanacak
    /// bir şey kalmaz).
    /// </summary>
    public enum BarcodeType
    {
        /// <summary>8 haneli GTIN-8 - kontrol hanesi doğrulanır.</summary>
        Ean8 = 1,

        /// <summary>13 haneli GTIN-13 - kontrol hanesi doğrulanır.</summary>
        Ean13 = 2,

        /// <summary>12 haneli GTIN-12 (UPC-A) - kontrol hanesi doğrulanır. Normalize edildiğinde EAN-13/GTIN-14 ile AYNI değere düşer (bkz. ProductBarcode.Normalize).</summary>
        UpcA = 3,

        /// <summary>Serbest alfanümerik sembol - kontrol hanesi doğrulanmaz.</summary>
        Code128 = 4,

        /// <summary>İşletmenin kendi ürettiği iç barkod (terazi etiketi, el yapımı etiket) - kontrol hanesi doğrulanmaz.</summary>
        Internal = 5
    }
}
