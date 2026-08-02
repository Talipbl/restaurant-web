using Volo.Abp.Reflection;

namespace Restaurant.Order
{
    public class OrderPermissions
    {
        public const string GroupName = "Order";

        public static class Orders
        {
            public const string Default = GroupName + ".Orders";
            public const string View = Default + ".View";
            public const string Create = Default + ".Create";
            public const string AddLine = Default + ".AddLine";
            public const string RemoveLine = Default + ".RemoveLine";
            public const string Close = Default + ".Close";
            public const string Cancel = Default + ".Cancel";
        }

        public static class Tables
        {
            public const string Default = GroupName + ".Tables";
            public const string View = Default + ".View";
            public const string Create = Default + ".Create";
            public const string Update = Default + ".Update";
            public const string Delete = Default + ".Delete";
        }

        public static string[] GetAll()
        {
            return ReflectionHelper.GetPublicConstantsRecursively(typeof(OrderPermissions));
        }
    }
}
