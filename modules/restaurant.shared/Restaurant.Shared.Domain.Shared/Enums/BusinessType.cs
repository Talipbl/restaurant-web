namespace Restaurant.Shared.Enums
{
    /// <summary>İşletme Türü</summary>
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
