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

    /// <summary>
    /// bkz. REST-229 - mutfak hazırlık süresi (FiredAt->ReadyAt) bu eşiği (dakika) aşan satırlar
    /// "eşik aşımı" listesinde işaretlenir. BURADA (Order modülünde DEĞİL) tanımlıdır çünkü
    /// TÜKETEN taraf (KitchenPerformanceAppService) Shared modülünde yaşar - Shared.Application,
    /// Order.Application.Contracts'a bağımlı ama Order.Domain'e (OrderSettings'in yaşadığı katman)
    /// DEĞİL; ayrı bir cross-module bağımlılık büyütmemek için ayar TÜKETİLDİĞİ YERDE tanımlandı.
    /// </summary>
    public const string KitchenPrepTimeThresholdMinutes = GroupName + ".KitchenPrepTimeThresholdMinutes";

    /// <summary>
    /// bkz. REST-231 - oturum kilidini PIN ile açmada izin verilen azami başarısız deneme sayısı.
    /// Bu sayıya ulaşıldığında PIN yolu kapanır, kullanıcı tam girişe (kullanıcı adı + parola) düşer.
    /// Varsayılan: 5.
    /// </summary>
    public const string MaxPinUnlockAttempts = GroupName + ".SessionLock.MaxPinUnlockAttempts";
}
