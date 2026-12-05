namespace Restaurant.Sync.Definition;

/// <summary>Reçete ve satış tanımı kanalının tel sözleşmesi.</summary>
public static class DefinitionSyncConsts
{
    public const int ProtocolVersion = 1;
    public const int MaxBatchBytes = 512 * 1024;
    public const string IngredientsSection = "Ingredients";
    public const string RecipesSection = "Recipes";

    /// <summary>Kiracının tedarikçileri ve tedarikçi-hammadde fiyatları.</summary>
    public const string SuppliersSection = "Suppliers";

    /// <summary>Kutunun şubesinin gönderilmiş satınalma siparişleri; kutuda yalnız eksik olan eklenir.</summary>
    public const string PurchaseOrdersSection = "PurchaseOrders";

    /// <summary>
    /// Kutunun şubesinin taraf olduğu gönderilmiş transferler ve kapanışı
    /// <see cref="ClosedTransferWindowDays"/> gün içinde olan teslim alınmış ya da iptal edilmiş transferler.
    /// </summary>
    public const string StockTransfersSection = "StockTransfers";

    /// <summary>
    /// Kapanmış transferin kutuya inmeye devam ettiği gün sayısı. Bu süreden uzun bağlantısız kalan kutu
    /// o sürede kapanan transferi almaz ve yeniden kurulur.
    /// </summary>
    public const int ClosedTransferWindowDays = 30;
}
