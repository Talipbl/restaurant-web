namespace Restaurant.Shared.Enums
{
    /// <summary>bkz. REST-271 - işletmenin türü. Segmentasyon ve varsayılan kurulum önerileri için.</summary>
    public enum BusinessType
    {
        Restaurant = 1,
        Cafe = 2,
        Patisserie = 3,
        Bar = 4,

        /// <summary>Bulut mutfak - salonu olmayan, yalnızca paket servis üreten işletme.</summary>
        CloudKitchen = 5
    }
}
