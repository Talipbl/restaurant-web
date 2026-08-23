namespace Restaurant.Shared.Settings;

public static class SharedSettings
{
    public const string GroupName = "Shared";
    public const string CurrentOrganizationUnitId = GroupName + ".CurrentOrganizationUnitId";

    /// <summary>
    /// bkz. REST-216 - nakit bahşişin kasa oturumunun beklenen nakit hesabına dahil edilip
    /// edilmeyeceği. Varsayılan: true (kasaya girer, beklenen nakde eklenir).
    /// </summary>
    public const string TipsCountTowardCash = GroupName + ".CashSessions.TipsCountTowardCash";
}
