namespace Restaurant.Sync;

/// <summary>
/// Senkronun hata kodları. Ön ek <c>Sync:</c>.
///
/// Kutunun kimlik doğrulaması BURADA hata üretmez: tanınmayan veya iptal edilmiş kutuya
/// istisna değil, <c>Accepted=false</c> dönülür (heartbeat ile aynı sözleşme).
/// Kutu "ulaşamıyorum" ile "tanınmıyorum" durumlarını ayırt edebilmelidir; istisna ikisini
/// aynı görünüme sokardı.
/// </summary>
public static class SyncErrorCodes
{
    public const string ReplayUnsupportedCommand = "Sync:Replay:UnsupportedCommand";
    public const string ReplayInvalidPayload = "Sync:Replay:InvalidPayload";
    public const string ReplayResultMismatch = "Sync:Replay:ResultMismatch";
    /// <summary>Sipariş ve ödeme kutudan yalnız olay olarak gelir; eski biçimli sipariş komutu kalıcı ret alır.</summary>
    public const string ReplayOrderCommandRetired = "Sync:Replay:OrderCommandRetired";
    /// <summary>Kasa oturumu, kasa hareketi ve iş günü kutudan yalnız olay olarak gelir; eski biçimli komutları kalıcı ret alır.</summary>
    public const string ReplayCashCommandRetired = "Sync:Replay:CashCommandRetired";
    /// <summary>Envanter belgeleri, satınalma siparişi ve stok hareketleri kutudan yalnız olay olarak gelir; eski biçimli komutları kalıcı ret alır.</summary>
    public const string ReplayInventoryCommandRetired = "Sync:Replay:InventoryCommandRetired";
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

    public const string BranchCommandNotDeliverable = "Sync:BranchCommand:NotDeliverable";
    public const string BranchCommandCannotBeCancelled = "Sync:BranchCommand:CannotBeCancelled";
    public const string BranchCommandScopeMismatch = "Sync:BranchCommand:ScopeMismatch";
    public const string BranchCommandEnvelopeConflict = "Sync:BranchCommand:EnvelopeConflict";
    public const string BranchCommandUnsupported = "Sync:BranchCommand:Unsupported";
    public const string BranchCommandInvalidPayload = "Sync:BranchCommand:InvalidPayload";
    public const string BranchCommandTargetUnavailable = "Sync:BranchCommand:TargetUnavailable";
    public const string BranchCommandRoutingDisabled = "Sync:BranchCommand:RoutingDisabled";

    /// <summary>Kutunun bağlı olduğu şube çözülemedi; snapshot şube daraltması yapılamaz.</summary>
    public const string BranchBoxHasNoOrganizationUnit = "Sync:Catalog:BoxHasNoOrganizationUnit";

    /// <summary>İstenen <c>since</c> damgası gelecekte; kutunun saati ileri gitmiş olabilir.</summary>
    public const string SinceIsInFuture = "Sync:Catalog:SinceIsInFuture";

    /// <summary>
    /// Kutunun protokol sürümü bulutun desteklediği en düşük sürümün altında; çözüm kutu
    /// yazılımını güncellemektir. Kutu bunu bulutun bildirdiği sürümün kendi sürümünden büyük
    /// olmasından çıkarır.
    /// </summary>
    public const string ProtocolBoxOutdated = "Sync:Protocol:BoxOutdated";

    /* ========================================
     * KUTU TARAFI
     * ======================================== */

    /// <summary>Buluttan gelen sürüm kutunun elindekinden eski; saat sıçraması işareti.</summary>
    public const string CatalogVersionWentBackwards = "Sync:Catalog:VersionWentBackwards";

    /// <summary>Bulut kutuyu tanımadı ya da kimliğini iptal etti.</summary>
    public const string CatalogSyncRejected = "Sync:Catalog:Rejected";

    public const string CatalogSequenceWentBackwards = "Sync:Catalog:SequenceWentBackwards";

    public const string CatalogFeedGap = "Sync:Catalog:FeedGap";

    /* ========================================
     * KİMLİK KANALI
     * ======================================== */

    /// <summary>Buluttan gelen kullanıcı sürümü kutunun elindekinden eski; saat sıçraması işareti.</summary>
    public const string IdentityVersionWentBackwards = "Sync:Identity:VersionWentBackwards";

    /// <summary>Bulut kutuyu kimlik kanalında tanımadı ya da kimliğini iptal etti.</summary>
    public const string IdentitySyncRejected = "Sync:Identity:Rejected";

    public const string IdentitySequenceWentBackwards = "Sync:Identity:SequenceWentBackwards";

    public const string IdentityFeedGap = "Sync:Identity:FeedGap";

    /* ========================================
     * YAPILANDIRMA KANALI
     * ======================================== */

    /// <summary>Buluttan gelen sürüm kutunun elindekinden eski; saat sıçraması işareti.</summary>
    public const string ConfigurationVersionWentBackwards = "Sync:Configuration:VersionWentBackwards";

    /// <summary>Bulut kutuyu yapılandırma kanalında tanımadı ya da kimliğini iptal etti.</summary>
    public const string ConfigurationSyncRejected = "Sync:Configuration:Rejected";

    /// <summary>
    /// Kutunun sözleşme sürümü bulutun desteklediğinden farklı. Snapshot ÜRETİLMEZ: yarım
    /// anlaşılan bir yapılandırma, hiç uygulanmamış yapılandırmadan tehlikelidir.
    /// </summary>
    public const string ConfigurationProtocolMismatch = "Sync:Configuration:ProtocolMismatch";

    /// <summary>
    /// Uygulanan snapshot'ın yerel olarak yeniden hesaplanan özeti bulutun bildirdiğiyle
    /// uyuşmuyor; aktarım bozulmuş olabilir. Watermark İLERLEMEZ.
    /// </summary>
    public const string ConfigurationHashMismatch = "Sync:Configuration:HashMismatch";

    /* ========================================
     * REÇETE ve SATIŞ TANIMLARI
     * ======================================== */

    public const string DefinitionSyncRejected = "Sync:Definition:Rejected";
    public const string DefinitionHashMismatch = "Sync:Definition:HashMismatch";
    public const string DefinitionSnapshotChanged = "Sync:Definition:SnapshotChanged";
    public const string DefinitionVersionWentBackwards = "Sync:Definition:VersionWentBackwards";
    public const string DefinitionSectionMissing = "Sync:Definition:SectionMissing";

    /* ========================================
     * BAŞLANGIÇ PAKETİ
     * ======================================== */

    /// <summary>
    /// Entity bootstrap kapsam kayıt defterinde sınıflandırılmamış. Kapsam default-deny'dir:
    /// sınıflandırılmamış bir entity pakete giremez.
    /// </summary>
    public const string BootstrapSectionNotClassified = "Sync:Bootstrap:SectionNotClassified";

    /// <summary>Paketin sözleşme sürümü kutunun desteklediğinden farklı; import başlamadan durur.</summary>
    public const string BootstrapProtocolMismatch = "Sync:Bootstrap:ProtocolMismatch";

    /// <summary>Paketi üreten bulutun veritabanı şeması kutunun şemasıyla aynı değil.</summary>
    public const string BootstrapSchemaMismatch = "Sync:Bootstrap:SchemaMismatch";

    /// <summary>
    /// Paket başka bir kutuya, kiracıya veya şubeye ait. Bu geçici bir hata DEĞİLDİR; yeniden
    /// denenmez, kalıcı güvenlik hatası olarak kaydedilir.
    /// </summary>
    public const string BootstrapPackageScopeMismatch = "Sync:Bootstrap:PackageScopeMismatch";

    /// <summary>İndirilen bölümün veya chunk'ın özeti manifestteki değerle uyuşmuyor.</summary>
    public const string BootstrapHashMismatch = "Sync:Bootstrap:HashMismatch";

    /// <summary>Manifestteki kayıt sayısı ile yerel sayım uyuşmuyor; Ready verilemez.</summary>
    public const string BootstrapRecordCountMismatch = "Sync:Bootstrap:RecordCountMismatch";

    /// <summary>Paketin son kullanma tarihi geçmiş; yeni paket üretilmeli.</summary>
    public const string BootstrapPackageExpired = "Sync:Bootstrap:PackageExpired";

    /// <summary>Hiç bölüm üretilmemiş bir paket indirilebilir yapılamaz.</summary>
    public const string BootstrapPackageHasNoSections = "Sync:Bootstrap:PackageHasNoSections";

    /// <summary>Paket artık hazırlanma aşamasında değil; bölüm eklenemez veya yeniden tamamlanamaz.</summary>
    public const string BootstrapPackageNotPreparing = "Sync:Bootstrap:PackageNotPreparing";

    /// <summary>İstenen paket bulunamadı veya indirilebilir durumda değil.</summary>
    public const string BootstrapPackageNotAvailable = "Sync:Bootstrap:PackageNotAvailable";

    /// <summary>
    /// Geçiş önkoşulu sağlanmadı: şubede açık sipariş, açık kasa oturumu veya açık iş günü var.
    /// Hangi kayıtların engel olduğu güvenli biçimde raporlanır.
    /// </summary>
    public const string BootstrapCutoverPreconditionsFailed = "Sync:Bootstrap:CutoverPreconditionsFailed";

    /// <summary>Tamamlanmış bir koşu yeniden başlatılamaz; yeni paket için yeni koşu açılır.</summary>
    public const string BootstrapRunAlreadyCompleted = "Sync:Bootstrap:RunAlreadyCompleted";

    /// <summary>
    /// Ready kapısı: registry'nin zorunlu saydığı bir bölüm pakette yok. Kutu eksik veriyle
    /// <c>Ready</c> olamaz — bölümün tanımı henüz yazılmamışsa da bu kod döner.
    /// </summary>
    public const string BootstrapRequiredSectionMissing = "Sync:Bootstrap:RequiredSectionMissing";

    /// <summary>
    /// Ready kapısı: kimlik kanalı (kullanıcı, rol, izin, şube ağacı, PIN) tam snapshot'ı
    /// bitirmedi. Bu bölümler pakete girmez, ama kutuya ulaşmaları zorunludur.
    /// </summary>
    public const string BootstrapIdentityIncomplete = "Sync:Bootstrap:IdentityIncomplete";

    /// <summary>
    /// Ready kapısı: katalog snapshot kanalı tam snapshot'ı bitirmedi. Katalog pakete girmez,
    /// fakat kutunun satışa açılması için eksiksiz uygulanmış olmalıdır.
    /// </summary>
    public const string BootstrapCatalogIncomplete = "Sync:Bootstrap:CatalogIncomplete";

    /* ========================================
     * YUKARI KANAL OLAYI (okuma kararının nedenleri)
     * ======================================== */

    /// <summary>Zarfta boş olamayan bir alan boş; olay kalıcı reddedilir.</summary>
    public const string EventEnvelopeInvalid = "Sync:Event:EnvelopeInvalid";

    /// <summary>Gövdenin özeti zarftakiyle tutmuyor; aktarım ya da gövde bozulmuş, kalıcı ret.</summary>
    public const string EventPayloadHashMismatch = "Sync:Event:PayloadHashMismatch";

    /// <summary>Bulut olay tipini tanımıyor; bulut güncellenince okunabilir, geçici ret.</summary>
    public const string EventTypeUnknown = "Sync:Event:TypeUnknown";

    /// <summary>Olayın şema sürümü bulutun bildiği en yeni sürümden büyük; geçici ret.</summary>
    public const string EventSchemaVersionTooNew = "Sync:Event:SchemaVersionTooNew";

    /// <summary>Olayın şema sürümü destek penceresinin altında; geçici ret.</summary>
    public const string EventSchemaVersionTooOld = "Sync:Event:SchemaVersionTooOld";

    /// <summary>Sürüm zincirinde eksik yükseltici var; geçici ret.</summary>
    public const string EventUpcasterMissing = "Sync:Event:UpcasterMissing";

    /// <summary>Gövdede boş olamayan ve varsayılanı olmayan bir alan eksik; olay bekletilir.</summary>
    public const string EventFieldMissing = "Sync:Event:FieldMissing";

    /// <summary>Kutuda olay yakalanırken kiracı ya da şube bağlamı yok; iş işlemi geri alınır.</summary>
    public const string EventContextMissing = "Sync:Event:ContextMissing";

    /* ========================================
     * YUKARI KANAL OLAYI (bulutta alım ve projeksiyon)
     * ======================================== */

    /// <summary>Kutu kimliği doğrulanamadı (bilinmiyor, iptal, kiracı/şube farklı, kimlik bilgisi geçersiz); kalıcı ret.</summary>
    public const string EventBoxRejected = "Sync:Event:BoxRejected";

    /// <summary>Gövdedeki kiracı ya da şube doğrulanmış kutununkinden farklı; kalıcı ret.</summary>
    public const string EventScopeMismatch = "Sync:Event:ScopeMismatch";

    /// <summary>Aynı olay kimliği farklı özetle ya da uygulanmış bir sıraya farklı olay geldi; kalıcı ret.</summary>
    public const string EventConflict = "Sync:Event:Conflict";

    /// <summary>Akışta önceki olay henüz gelmedi; olay bekler, geçici ret.</summary>
    public const string EventSequenceGap = "Sync:Event:SequenceGap";

    /// <summary>Olayın bağlı olduğu başka bir aggregate bulutta henüz yok; geçici ret.</summary>
    public const string EventDependencyMissing = "Sync:Event:DependencyMissing";

    /// <summary>Aggregate bulutta başka bir şubenin sahipliğinde; akış bekletilir.</summary>
    public const string EventOwnershipMismatch = "Sync:Event:OwnershipMismatch";

    /// <summary>Belgenin owned satırları satır anahtarı taşımıyor, bulutta eşlenemiyor; akış bekletilir.</summary>
    public const string EventLineKeyMissing = "Sync:Event:LineKeyMissing";

    /// <summary>Olaydaki kullanıcı bulutta pasif ya da yok; olay uygulandı, mutabakat işareti.</summary>
    public const string EventActorInactive = "Sync:Event:ActorInactive";
    /// <summary>Kasa kapanışının toplamları bulutun toplamlarından farklı; olay uygulandı, mutabakat işareti açıldı.</summary>
    public const string EventCashDifference = "Sync:Event:CashDifference";

    /// <summary>Aggregate'i kutu oluşturmaz, yalnız bulutta var olanı değiştirir; bulutta yoksa kalıcı ret.</summary>
    public const string EventAggregateNotCreatable = "Sync:Event:AggregateNotCreatable";

    /// <summary>Aggregate'in buluttaki durumunda yazar şube değil (ör. gönderilmemiş satınalma siparişi); kalıcı ret.</summary>
    public const string EventAuthorityMismatch = "Sync:Event:AuthorityMismatch";

    /// <summary>Transferin bu durumunu olayı gönderen şube yazamaz (gönderimi kaynak, teslim ve iptali hedef yapar); kalıcı ret.</summary>
    public const string EventTransferSideMismatch = "Sync:Event:TransferSideMismatch";

    /// <summary>Gönderilmiş transfer hedef kutuda iptal edildi, kaynak şubenin kutusu var; bulut kaynak stoğuna dokunmadı, mutabakat işareti.</summary>
    public const string EventTransferRestorePending = "Sync:Event:TransferRestorePending";

    /// <summary>Olay uygulanırken beklenmeyen hata; geçici ret.</summary>
    public const string EventProjectionFailed = "Sync:Event:ProjectionFailed";

    /* ========================================
     * CUTOVER ONAYI
     * ======================================== */

    /// <summary>Şube/kutu için geçerli bir kiracı onayı yok; host geçişi başlatamaz.</summary>
    public const string CutoverAuthorizationMissing = "Sync:CutoverAuthorization:Missing";

    /// <summary>
    /// Onayın YENİ geçiş başlatma süresi dolmuş. Pakete bağlanmış onay süre dolsa da
    /// tüketilebilir; bu kod yalnız yeni bir <c>prepare</c> yolunda çıkar.
    /// </summary>
    public const string CutoverAuthorizationExpired = "Sync:CutoverAuthorization:Expired";

    public const string CutoverAuthorizationRevoked = "Sync:CutoverAuthorization:Revoked";

    public const string CutoverAuthorizationAlreadyConsumed = "Sync:CutoverAuthorization:AlreadyConsumed";

    /// <summary>Onay başka bir şube veya kutu için verilmiş.</summary>
    public const string CutoverAuthorizationScopeMismatch = "Sync:CutoverAuthorization:ScopeMismatch";

    /// <summary>Aktive edilmek istenen paket, onayın bağlandığı paket değil.</summary>
    public const string CutoverAuthorizationPackageMismatch = "Sync:CutoverAuthorization:PackageMismatch";

    /// <summary>Aynı kutu için zaten açık bir onay var; ikinci onay açılmaz.</summary>
    public const string CutoverAuthorizationAlreadyOpen = "Sync:CutoverAuthorization:AlreadyOpen";

    /// <summary>Onayı veren kişinin o şubeye erişimi yok (şube müdürü başka şubeye onay veremez).</summary>
    public const string CutoverAuthorizationBranchNotAccessible = "Sync:CutoverAuthorization:BranchNotAccessible";
}
