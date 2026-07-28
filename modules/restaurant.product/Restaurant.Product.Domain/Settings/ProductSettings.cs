namespace Restaurant.Products.Settings;

public static class ProductSettings
{
    public const string GroupName = "Product";

    /// <summary>
    /// Fiyat/maliyet kâr marjı doğrulamasında kullanılan asgari kâr marjı yüzdesi (bkz. ProductManager.IsPriceReasonable).
    /// </summary>
    public const string MinimumProfitMarginPercentage = GroupName + ".MinimumProfitMarginPercentage";

    /// <summary>
    /// Yeni ürün oluştururken para birimi belirtilmezse kullanılacak varsayılan para birimi.
    /// </summary>
    public const string DefaultCurrency = GroupName + ".DefaultCurrency";
}
