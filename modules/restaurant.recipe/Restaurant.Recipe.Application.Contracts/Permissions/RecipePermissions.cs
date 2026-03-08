using Volo.Abp.Reflection;

namespace Restaurant.Recipes.Permissions;

public class RecipePermissions
{
    public const string GroupName = "Recipe";

    public static string[] GetAll()
    {
        return ReflectionHelper.GetPublicConstantsRecursively(typeof(RecipePermissions));
    }
}
