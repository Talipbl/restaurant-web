namespace Restaurant.Shared.Settings;

public static class SharedSettings
{
    public const string GroupName = "Shared";
    public const string CurrentOrganizationUnitId = GroupName + ".CurrentOrganizationUnitId";

    /// <summary>
    /// Nakit bahşişin kasa oturumunun beklenen nakit hesabına dahil edilip
    /// edilmeyeceği. Varsayılan: true (kasaya girer, beklenen nakde eklenir).
    /// </summary>
    public const string TipsCountTowardCash = GroupName + ".CashSessions.TipsCountTowardCash";

    /// <summary>
    /// Mutfak hazırlık süresi eşiği (dakika). Bu süreyi aşan siparişler için mutfak hazırlık süresi uyarısı verilir.
    /// </summary>
    public const string KitchenPrepTimeThresholdMinutes = GroupName + ".KitchenPrepTimeThresholdMinutes";

    /// <summary>
    /// Müşteri PIN kilidini açmak için maksimum deneme sayısı. Bu sayıyı aşan denemelerden sonra PIN kilidi devre dışı bırakılır.
    /// </summary>
    public const string MaxPinUnlockAttempts = GroupName + ".SessionLock.MaxPinUnlockAttempts";
}
