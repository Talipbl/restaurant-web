using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;
using Restaurant.Products.Localization;

namespace Restaurant.Products.Permissions;

public class ProductPermissionDefinitionProvider : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var myGroup = context.AddGroup(ProductPermissions.GroupName, L("Permission:Product"));

        var products = myGroup.AddPermission(ProductPermissions.Products.Default, L("Permission:Products"));
        products.AddChild(ProductPermissions.Products.Create, L("Permission:Create"));
        products.AddChild(ProductPermissions.Products.Update, L("Permission:Edit"));
        products.AddChild(ProductPermissions.Products.Delete, L("Permission:Delete"));
        products.AddChild(ProductPermissions.Products.ViewCostHistory, L("Permission:ViewCostHistory"));

        var productCategories = myGroup.AddPermission(ProductPermissions.ProductCategories.Default, L("Permission:ProductCategories"));
        productCategories.AddChild(ProductPermissions.ProductCategories.Create, L("Permission:Create"));
        productCategories.AddChild(ProductPermissions.ProductCategories.Update, L("Permission:Edit"));
        productCategories.AddChild(ProductPermissions.ProductCategories.Delete, L("Permission:Delete"));

        var settings = myGroup.AddPermission(ProductPermissions.Settings.Default, L("Permission:Settings"));
        settings.AddChild(ProductPermissions.Settings.Manage, L("Permission:Manage"));

        var departments = myGroup.AddPermission(ProductPermissions.Departments.Default, L("Permission:Departments"));
        departments.AddChild(ProductPermissions.Departments.Create, L("Permission:Create"));
        departments.AddChild(ProductPermissions.Departments.Update, L("Permission:Edit"));
        departments.AddChild(ProductPermissions.Departments.Delete, L("Permission:Delete"));
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<ProductResource>(name);
    }
}
