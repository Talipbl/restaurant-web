using Volo.Abp.Reflection;

namespace Restaurant.Shared.Permissions;

public class SharedPermissions
{
    public const string GroupName = "Shared";

    public static string[] GetAll()
    {
        return ReflectionHelper.GetPublicConstantsRecursively(typeof(SharedPermissions));
    }
}
