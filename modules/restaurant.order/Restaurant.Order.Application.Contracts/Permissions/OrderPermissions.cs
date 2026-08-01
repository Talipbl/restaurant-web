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
        }

        public static string[] GetAll()
        {
            return ReflectionHelper.GetPublicConstantsRecursively(typeof(OrderPermissions));
        }
    }
}
