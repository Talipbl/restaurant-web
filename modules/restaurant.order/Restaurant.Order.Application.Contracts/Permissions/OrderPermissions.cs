using Volo.Abp.Reflection;

namespace Restaurant.Order
{
    public class OrderPermissions
    {
        public const string GroupName = "Order";

        public static string[] GetAll()
        {
            return ReflectionHelper.GetPublicConstantsRecursively(typeof(OrderPermissions));
        }
    }
}
