using Volo.Abp.Authorization.Permissions;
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
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<RecipeResource>(name);
    }
}
