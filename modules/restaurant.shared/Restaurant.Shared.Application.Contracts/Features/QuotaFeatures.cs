namespace Restaurant.Shared.Features;

/// <summary>
/// QuotaFeatures sınıfı, uygulama içinde belirli özelliklerin (features) kotasını tanımlayan sabitleri içerir. Bu sınıf, kotaların yönetimi ve kontrolü için kullanılacak olan özellik adlarını ve sınırsız kullanım durumunu temsil eden bir sabiti sağlar.
/// </summary>
public static class QuotaFeatures
{
    public const string GroupName = "Restaurant.Quotas";

    public const string MaxOrganizationUnits = GroupName + ".MaxOrganizationUnits";
    public const string MaxUsers = GroupName + ".MaxUsers";
    public const string MaxProducts = GroupName + ".MaxProducts";

    /// <summary>Sınırsız kullanım durumunu temsil eder.</summary>
    public const int Unlimited = -1;
}
