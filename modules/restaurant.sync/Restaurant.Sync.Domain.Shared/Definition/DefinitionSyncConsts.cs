namespace Restaurant.Sync.Definition;

/// <summary>REST-327 reçete ve satış tanımı kanalının tel sözleşmesi.</summary>
public static class DefinitionSyncConsts
{
    public const int ProtocolVersion = 1;
    public const int MaxBatchBytes = 512 * 1024;
    public const string IngredientsSection = "Ingredients";
    public const string RecipesSection = "Recipes";
}
