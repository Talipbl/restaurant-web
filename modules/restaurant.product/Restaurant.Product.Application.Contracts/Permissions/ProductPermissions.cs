using Volo.Abp.Reflection;

namespace Restaurant.Products.Permissions;

public class ProductPermissions
{
    public const string GroupName = "Product";

    public static class Products
    {
        public const string Default = GroupName + ".Products";
        public const string Create = Default + ".Create";
        public const string Update = Default + ".Update";
        public const string Delete = Default + ".Delete";
        public const string ViewCostHistory = Default + ".ViewCostHistory";
    }

    public static class ProductCategories
    {
        public const string Default = GroupName + ".ProductCategories";
        public const string Create = Default + ".Create";
        public const string Update = Default + ".Update";
        public const string Delete = Default + ".Delete";
    }

    public static class Settings
    {
        public const string Default = GroupName + ".Settings";
        public const string Manage = Default + ".Manage";
    }

    /// <summary>bkz. REST-218 - gelir merkezi (bar/mutfak/vb); OrganizationType.Department İLE KARIŞTIRILMAMALI (bkz. Department entity sınıf üstü açıklaması).</summary>
    public static class Departments
    {
        public const string Default = GroupName + ".Departments";
        public const string Create = Default + ".Create";
        public const string Update = Default + ".Update";
        public const string Delete = Default + ".Delete";
    }

    public static string[] GetAll()
    {
        return ReflectionHelper.GetPublicConstantsRecursively(typeof(ProductPermissions));
    }
}
