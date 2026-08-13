namespace Restaurant.Inventory.Settings;

public static class InventorySettings
{
    public const string GroupName = "Inventory";

    /// <summary>
    /// Stok düşümünün (ConsumeStockAsync) mevcut stoğun altına inmesine izin verilip verilmeyeceği.
    /// </summary>
    public const string AllowNegativeStock = GroupName + ".AllowNegativeStock";

    /// <summary>
    /// Yeni ingredient oluştururken fire oranı belirtilmezse kullanılacak varsayılan fire oranı (%).
    /// </summary>
    public const string DefaultWasteRate = GroupName + ".DefaultWasteRate";

    /// <summary>
    /// Satılan bir ürünün, satışın yapıldığı şubede geçerli aktif reçetesi yoksa satış reddedilsin
    /// mi (true - sipariş kapatma işlemi geri alınır) yoksa uyarı loglanıp o satır için malzeme
    /// düşümü atlanıp devam mı edilsin (false, varsayılan) - bkz. REST-104/136.
    /// </summary>
    public const string RejectSaleWithoutRecipe = GroupName + ".RejectSaleWithoutRecipe";

    /// <summary>
    /// Mal kabulde fatura birim fiyatının, sipariş birim fiyatından yüzde kaç sapmasına kadar
    /// uyarı üretilmeyeceği eşiği (bkz. REST-158). Bu eşik yalnızca kullanıcıya UYARI göstermek
    /// için kullanılır - sapma ne olursa olsun gerçekleşen (fatura) fiyat maliyete yazılır,
    /// onay akışı Faz 2 kapsamı dışıdır.
    /// </summary>
    public const string PriceDeviationWarningThreshold = GroupName + ".PriceDeviationWarningThreshold";

    /// <summary>
    /// Otomatik sipariş önerisinde (bkz. REST-145/161) günlük tüketim hızının hesaplanacağı
    /// geriye dönük gün sayısı.
    /// </summary>
    public const string ConsumptionLookbackDays = GroupName + ".ConsumptionLookbackDays";

    /// <summary>
    /// Sipariş önerisi formülünde tedarik süresine eklenen emniyet stoğu gün sayısı
    /// (bkz. REST-145/162).
    /// </summary>
    public const string SafetyStockDays = GroupName + ".SafetyStockDays";

    /// <summary>
    /// Sipariş önerisi hesaplanırken Ingredient.LeadTimeDays tanımsız olan malzemeler için
    /// kullanılacak varsayılan tedarik süresi (bkz. REST-145/162) - öneride bu durum işaretlenir.
    /// </summary>
    public const string DefaultLeadTimeDays = GroupName + ".DefaultLeadTimeDays";

    /// <summary>
    /// "SKT'si yaklaşan partiler" uyarı listesinde (bkz. REST-176) bir partinin kaç gün kala
    /// listeye düşeceği. SKT'si zaten geçmiş partiler bu eşikten bağımsız olarak her zaman
    /// listelenir (bkz. IStockBatchRepository.GetExpiringAsync dokümanı).
    /// </summary>
    public const string ExpirationWarningDays = GroupName + ".ExpirationWarningDays";
}
