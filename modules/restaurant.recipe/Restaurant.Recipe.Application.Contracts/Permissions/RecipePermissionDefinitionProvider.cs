using Restaurant.Recipes.Features;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Features;
using Volo.Abp.Localization;
using Restaurant.Recipes.Localization;

namespace Restaurant.Recipes.Permissions;

public class RecipePermissionDefinitionProvider : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var myGroup = context.AddGroup(RecipePermissions.GroupName, L("Permission:Recipe"));

        var recipes = myGroup.AddPermission(RecipePermissions.Recipes.Default, L("Permission:Recipes"));
        recipes.AddChild(RecipePermissions.Recipes.Create, L("Permission:Create"));
        recipes.AddChild(RecipePermissions.Recipes.CreateForAllOrganizationUnits, L("Permission:CreateForAllOrganizationUnits"));
        recipes.AddChild(RecipePermissions.Recipes.Update, L("Permission:Edit"));
        recipes.AddChild(RecipePermissions.Recipes.Delete, L("Permission:Delete"));
        recipes.AddChild(RecipePermissions.Recipes.Activate, L("Permission:Activate"));
        recipes.AddChild(RecipePermissions.Recipes.Deactivate, L("Permission:Deactivate"));
        recipes.AddChild(RecipePermissions.Recipes.CalculateCost, L("Permission:CalculateCost"));
        recipes.AddChild(RecipePermissions.Recipes.UpdateProductCostFromRecipe, L("Permission:UpdateProductCostFromRecipe"));

        // RequireFeatures parent-child izin ağacında miras almıyor, her alt izne tek tek uygulanır.
        RequireFeaturesRecursively(recipes, RecipeFeatures.GroupName);
    }

    private static void RequireFeaturesRecursively(PermissionDefinition permission, params string[] features)
    {
        permission.RequireFeatures(features);
        foreach (var child in permission.Children)
        {
            RequireFeaturesRecursively(child, features);
        }
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<RecipeResource>(name);
    }
}
