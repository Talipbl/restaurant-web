using Volo.Abp.Reflection;

namespace Restaurant.Recipes.Permissions;

public class RecipePermissions
{
    public const string GroupName = "Recipe";

    public static class Recipes
    {
        public const string Default = GroupName + ".Recipes";
        public const string Create = Default + ".Create";
        public const string CreateForAllOrganizationUnits = Default + ".CreateForAllOrganizationUnits";
        public const string Update = Default + ".Update";
        public const string Delete = Default + ".Delete";
        public const string Activate = Default + ".Activate";
        public const string Deactivate = Default + ".Deactivate";
        public const string CalculateCost = Default + ".CalculateCost";
        public const string UpdateProductCostFromRecipe = Default + ".UpdateProductCostFromRecipe";
    }

    public static string[] GetAll()
    {
        return ReflectionHelper.GetPublicConstantsRecursively(typeof(RecipePermissions));
    }
}
