namespace Restaurant.Recipes;

public static class RecipeDbProperties
{
    public static string DbTablePrefix { get; set; } = "Recipe";

    public static string? DbSchema { get; set; } = null;

    public const string ConnectionStringName = "Recipe";
}
