using Volo.Abp.Reflection;

namespace Restaurant.Shared.Permissions;

public class SharedPermissions
{
    public const string GroupName = "Shared";

    public static class OrganizationUnits
    {
        public const string Default = GroupName + ".OrganizationUnits";
        public const string View = Default + ".View";
        public const string Create = Default + ".Create";
        public const string Edit = Default + ".Edit";
        public const string Delete = Default + ".Delete";
        public const string ManageUsers = Default + ".ManageUsers";
        public const string ViewAll = Default + ".ViewAll"; // Admin: Tüm OU'ları görebilir
    }

    public static string[] GetAll()
    {
        return ReflectionHelper.GetPublicConstantsRecursively(typeof(SharedPermissions));
    }
}
