namespace Restaurant.Products.Enums
{
    /// <summary>
    /// Barkod sembolojisini ve doğrulama kurallarını belirler. EAN ve UPC türlerinde kontrol hanesi doğrulanırken, Code128 ve dahili barkodlarda serbest format kullanılır.
    /// </summary>
    public enum BarcodeType
    {
        /// <summary>8 haneli GTIN-8 barkodu. Kontrol hanesi doğrulanır.</summary>
        Ean8 = 1,

        /// <summary>13 haneli GTIN-13 barkodu. Kontrol hanesi doğrulanır.</summary>
        Ean13 = 2,

        /// <summary>12 haneli GTIN-12 (UPC-A) barkodu. Kontrol hanesi doğrulanır.</summary>
        UpcA = 3,

        /// <summary>Serbest alfanümerik semboloji. Kontrol hanesi doğrulanmaz.</summary>
        Code128 = 4,

        /// <summary>İşletmeye özel iç barkod veya terazi etiketi. Kontrol hanesi doğrulanmaz.</summary>
        Internal = 5
    }
}
