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
    public const string ReplayUnsupportedCommand = "Sync:Replay:UnsupportedCommand";
    public const string ReplayInvalidPayload = "Sync:Replay:InvalidPayload";
    public const string ReplayResultMismatch = "Sync:Replay:ResultMismatch";
    public const string ReplayLineMappingMissing = "Sync:Replay:LineMappingMissing";
    public const string ReplayRejected = "Sync:Replay:Rejected";
    public const string ReplaySequenceMismatch = "Sync:Replay:SequenceMismatch";
    public const string ReplayConflict = "Sync:Replay:Conflict";
    public const string ReplayBlocked = "Sync:Replay:Blocked";
    public const string ReplayDisabled = "Sync:Replay:Disabled";
    public const string ReplayCatalogMismatch = "Sync:Replay:CatalogMismatch";
    public const string ReplayExecutionFailed = "Sync:Replay:ExecutionFailed";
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
