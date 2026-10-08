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
}
