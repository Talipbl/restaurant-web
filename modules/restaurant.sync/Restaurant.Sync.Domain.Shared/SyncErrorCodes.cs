namespace Restaurant.Sync;

/// <summary>
/// bkz. REST-296 - katalog senkronunun hata kodları. Ön ek <c>Sync:</c>.
///
/// Kutunun kimlik doğrulaması BURADA hata üretmez: tanınmayan veya iptal edilmiş kutuya
/// istisna değil, <c>Accepted=false</c> dönülür (REST-281'deki heartbeat ile aynı sözleşme).
/// Kutu "ulaşamıyorum" ile "tanınmıyorum" durumlarını ayırt edebilmelidir; istisna ikisini
/// aynı görünüme sokardı.
/// </summary>
public static class SyncErrorCodes
{
    public const string CommandNotClaimable = "Sync:Command:NotClaimable";

    public const string CommandLeaseLost = "Sync:Command:LeaseLost";

    public const string CommandContextMissing = "Sync:Command:ContextMissing";

    public const string CommandAggregateIdMissing = "Sync:Command:AggregateIdMissing";

    /// <summary>Kutunun bağlı olduğu şube çözülemedi; snapshot şube daraltması yapılamaz.</summary>
    public const string BranchBoxHasNoOrganizationUnit = "Sync:Catalog:BoxHasNoOrganizationUnit";

    /// <summary>İstenen <c>since</c> damgası gelecekte; kutunun saati ileri gitmiş olabilir.</summary>
    public const string SinceIsInFuture = "Sync:Catalog:SinceIsInFuture";

    /* ========================================
     * KUTU TARAFI (bkz. REST-296 dilim 2)
     * ======================================== */

    /// <summary>Buluttan gelen sürüm kutunun elindekinden eski; saat sıçraması işareti.</summary>
    public const string CatalogVersionWentBackwards = "Sync:Catalog:VersionWentBackwards";

    /// <summary>Bulut kutuyu tanımadı ya da kimliğini iptal etti.</summary>
    public const string CatalogSyncRejected = "Sync:Catalog:Rejected";

    /* ========================================
     * KİMLİK KANALI (bkz. REST-297)
     * ======================================== */

    /// <summary>Buluttan gelen kullanıcı sürümü kutunun elindekinden eski; saat sıçraması işareti.</summary>
    public const string IdentityVersionWentBackwards = "Sync:Identity:VersionWentBackwards";

    /// <summary>Bulut kutuyu kimlik kanalında tanımadı ya da kimliğini iptal etti.</summary>
    public const string IdentitySyncRejected = "Sync:Identity:Rejected";
}
