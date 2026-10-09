using Restaurant.Devices.Entities;
using Restaurant.Inventory.Entities;
using Restaurant.Order.Entities;
using Restaurant.Products.Entities;
using Restaurant.Recipes;
using Restaurant.Shared.Entities;
using Restaurant.Shared.MultiTenancy;
using Restaurant.Shared.Onboarding;
using Restaurant.Sync.Bootstrap;
using Restaurant.Sync.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.SettingManagement;
using Volo.Abp.TenantManagement;

// bkz. CLAUDE.md → modül adlandırması: `Restaurant.Order` bir AD ALANI, `Order` ise bir entity.
// Aynı kapsamda ikisi çakışıyor; takma ad çakışmayı tek yerde çözer.
using OrderEntity = Restaurant.Order.Entities.Order;

namespace Restaurant.Sync.Bootstrap;

/// <summary>
/// Başlangıç paketinin kapsam kayıt defteri.
///
/// <para>
/// <b>Default-deny.</b> Bir entity burada sınıflandırılmamışsa pakete giremez ve
/// <c>BootstrapSectionRegistry_Tests</c> kırılır. Kalıp <see cref="SyncReplayRegistry"/>'den
/// alındı: orada da sınıflandırılmamış bir komut host'u açtırmıyor. Sebep aynı — kapsamı
/// "unutulmuş" bir entity, sessizce ya eksik veri ya da <b>başka şubenin verisi</b> demektir ve
/// kiracı/şube sınırını delen her bulgu P0'dır.
/// </para>
///
/// <para>
/// Kararların gerekçesi <c>modules/restaurant.sync/BOOTSTRAP-SCOPE.md</c>'de. İkisi ayrışırsa
/// <b>burası haklıdır</b>; belge güncellenir.
/// </para>
/// </summary>
public class BootstrapSectionRegistry : ISingletonDependency
{
    private readonly Dictionary<Type, BootstrapEntityRegistration> _entries = new();

    /// <summary>Sınıflandırılmış entity sayısı; mimari testin kapsam ölçüsü.</summary>
    public int RegistrationCount => _entries.Count;

    public BootstrapSectionRegistry()
    {
        /* ========================================
         * 1 - KİMLİK ve ŞUBE BAĞLAMI
         * ======================================== */

        Required<Tenant>("Tenant", BootstrapScopeFilter.Manual, sequence: 10, atomicGroup: 1,
            "Yalnız kutunun KENDİ kiracısının tek satırı; bağlantı dizesi ve host yönetim alanları taşınmaz.");

        ExternalChannel<OrganizationUnit>("OrganizationUnits",
            "Kutunun şubesi + kök zincirindeki üst OU'lar. Kardeş şubeler GİRMEZ - ağaç sorgusu " +
            "kolayca tüm kiracıyı çeker, filtre elle yazılır.");

        Required<Setting>("Settings", BootstrapScopeFilter.Manual, sequence: 30, atomicGroup: 1,
            "Başlangıçta ve REST-326 sürekli yapılandırma aynasında aynı kapsam sabitiyle taşınır.");

        Required<FeatureValue>("Features", BootstrapScopeFilter.Manual, sequence: 40, atomicGroup: 1,
            "Kiracı seviyesi feature değerleri; Settings ile aynı gerekçe.");

        ExternalChannel<IdentityRole>("Roles",
            "TAM küme aynalanır: IdentityRole denetim damgası taşımaz ve soft-delete değildir, " +
            "delta kurulursa silinen rol kopyada sonsuza dek yaşar (bkz. REST-297).");

        ExternalChannel<PermissionGrant>("PermissionGrants",
            "TAM küme aynalanır: PermissionGrant hiçbir denetim alanı taşımaz (Entity<Guid>), " +
            "geri alınan izin delta ile öğrenilemez.");

        ExternalChannel<IdentityUser>("Users",
            "Şubeye bağlı kullanıcılar + rol/OU üyelikleri. Parola hash'i TAŞINMAZ (ADR 2026-09-03).");

        ExternalChannel<UserPin>("UserPins",
            "Kesintide yerel giriş PIN hash'ine dayanır.");

        /* ========================================
         * 2 - ŞUBE AYARLARI ve TERMİNALLER
         * ======================================== */

        Required<BranchSecuritySettings>("BranchSettings", BootstrapScopeFilter.TenantOnly, sequence: 90, atomicGroup: 3,
            "Şube güvenlik davranışı.");

        Required<BranchDaySettings>("BranchSettings", BootstrapScopeFilter.TenantOnly, sequence: 90, atomicGroup: 3,
            "Gün açılış/kapanış davranışı.");

        Required<BranchOperationState>("BranchSettings", BootstrapScopeFilter.Manual, sequence: 90, atomicGroup: 3,
            "PK'nın kendisi şube kimliğidir ve entity bilinçli olarak IMultiOrganizationUnit " +
            "taşımaz (guard fail-open olmasın diye) - filtre elle yazılır.");

        Required<HardwareTerminal>("Terminals", BootstrapScopeFilter.TenantAndOu, sequence: 100, atomicGroup: 3,
            "Kutu terminalleri yönetir; OrderSequence.TerminalId buna bağlıdır.");

        Required<Device>("Terminals", BootstrapScopeFilter.TenantAndOu, sequence: 100, atomicGroup: 3,
            "Yazıcı/çekmece/ödeme cihazı kayıtları. Kutu komutu KENDİ kuyruğundan üretir ama " +
            "cihazın DriverKey ve bağlantı bilgisi olmadan adaptörü çözemez. " +
            "NOT: tip HardwareTerminal.cs dosyasının İÇİNDE tanımlı - dosya adına bakan bir " +
            "envanter bunu atlar (mimari test yakaladı).");

        Optional<TenantProfile>("TenantProfile", BootstrapScopeFilter.TenantOnly, sequence: 105, atomicGroup: 3,
            "İşletme kimliği (unvan, vergi bilgisi). Bugün yalnız bulut yönetim ekranında " +
            "kullanılıyor; fiş başlığı yazdırma (E4) geldiğinde kutuda gerekecek. Optional: tek " +
            "satır, maliyeti yok, eksikliği Ready'yi engellemez.");

        /* ========================================
         * 3 - KATALOG
         * ======================================== */

        ExternalChannel<ProductCategory>("Catalog", "Katalog snapshot kanalıyla gelir.");
        ExternalChannel<Product>("Catalog", "Katalog snapshot kanalıyla soft-delete dâhil gelir.");
        ExternalChannel<ProductVariant>("Catalog", "Katalog snapshot kanalıyla ürün kökü içinde gelir.");
        ExternalChannel<ProductVariantPrice>("Catalog", "Katalog snapshot kanalı şube fiyatını taşır.");
        ExternalChannel<ProductBarcode>("Catalog", "Katalog snapshot kanalı barkodları taşır.");
        ExternalChannel<ProductOrganizationUnit>("Catalog", "Katalog snapshot kanalı şube uygunluğunu taşır.");
        ExternalChannel<ProductComponent>("Catalog", "Katalog snapshot kanalı kombo bileşenlerini taşır.");
        ExternalChannel<ModifierGroup>("Catalog", "Katalog snapshot kanalıyla gelir.");
        ExternalChannel<ModifierOption>("Catalog", "Katalog snapshot kanalıyla grup kökü içinde gelir.");
        ExternalChannel<ModifierOptionOrganizationUnit>("Catalog", "Katalog snapshot kanalı şube uygunluğunu taşır.");
        ExternalChannel<ModifierIngredientDelta>("Catalog", "Katalog snapshot kanalıyla seçenek kökü içinde gelir.");
        ExternalChannel<ProductModifierGroupAssignment>("Catalog", "Katalog snapshot kanalı ürün kökü içinde bağı taşır.");
        ExternalChannel<Menu>("Catalog", "Katalog snapshot kanalıyla owned çocuklarıyla birlikte gelir.");
        ExternalChannel<MenuItem>("Catalog", "Katalog snapshot kanalıyla menü kökü içinde gelir.");
        ExternalChannel<Campaign>("Catalog", "Katalog snapshot kanalıyla owned çocuklarıyla birlikte gelir.");
        ExternalChannel<Department>("Catalog", "Katalog snapshot kanalı şubeye daraltarak taşır.");
        ExternalChannel<Table>("Catalog", "Katalog snapshot kanalı şubeye daraltarak taşır.");

        Optional<ProductCostSnapshot>("CostSnapshots", BootstrapScopeFilter.TenantAndOu, sequence: 280, atomicGroup: 4,
            "Satır maliyeti OrderLine.UnitCost'ta zaten donmuş; yalnız maliyet ekranı için.");

        /* ========================================
         * 4 - HAMMADDE ve STOK BAKİYESİ
         * ======================================== */

        Required<IngredientDefinition>("Ingredients", BootstrapScopeFilter.TenantOnly, sequence: 290, atomicGroup: 5,
            "Kiracı geneli hammadde tanımı.");

        DependencyOnly<Supplier>("Suppliers", BootstrapScopeFilter.TenantOnly, sequence: 300, atomicGroup: 5,
            "Yalnız taşınan belgelerin ve hammaddelerin gösterdiği tedarikçiler: satın alma siparişi, " +
            "tedarikçi iadesi ve Ingredient.PreferredSupplierId (gerçek FK - atlanırsa StockBalances kutuda " +
            "FK ihlaliyle düşer).");

        DependencyOnly<SupplierIngredient>("Suppliers", BootstrapScopeFilter.TenantOnly, sequence: 310, atomicGroup: 5,
            "Taşınan tedarikçilerin hammadde bağları.");

        Required<Ingredient>("StockBalances", BootstrapScopeFilter.TenantAndOu, sequence: 320, atomicGroup: 5,
            "GÜNCEL BAKİYE OTORİTATİF taşınır; hareket geçmişinden yeniden hesaplanmaz.");

        Required<StockBatch>("StockBalances", BootstrapScopeFilter.TenantAndOu, sequence: 330, atomicGroup: 5,
            "Açık partiler tam; kapanmışlar pencereye tabi.");

        Optional<IngredientCostHistory>("IngredientCosts", BootstrapScopeFilter.TenantAndOu, sequence: 340, atomicGroup: 5,
            "Maliyet grafiği.");

        /* ========================================
         * 5 - REÇETE
         * ======================================== */

        Required<Recipe>("Recipes", BootstrapScopeFilter.TenantOnly, sequence: 350, atomicGroup: 6,
            "Owned çocukları (RecipeItem, RecipeSubRecipe, RecipeOrganizationUnit) kökle taşınır; " +
            "soft-delete dahil.");

        Required<RecipeVersion>("Recipes", BootstrapScopeFilter.TenantOnly, sequence: 360, atomicGroup: 6,
            "TARİHSEL siparişin hangi reçete sürümüyle üretildiği buna bağlı - pencerelenirse " +
            "eski sipariş çözülemez, bu yüzden TAM taşınır.");

        /* ========================================
         * 6 - KAPANMIŞ GÜN ve KASA
         * ======================================== */

        Required<BusinessDay>("BusinessDays", BootstrapScopeFilter.TenantAndOu, sequence: 370, atomicGroup: 7,
            "Yalnız KAPANMIŞ günler; açık gün varken cutover reddedilir (kabul kriteri 5).");

        Required<CashSession>("CashSessions", BootstrapScopeFilter.TenantAndOu, sequence: 380, atomicGroup: 7,
            "Yalnız kapanmış oturumlar.");

        Required<CashMovement>("CashSessions", BootstrapScopeFilter.TenantAndOu, sequence: 390, atomicGroup: 7,
            "Kasa hareketleri.");

        Optional<DayEndReport>("DayEndReports", BootstrapScopeFilter.TenantAndOu, sequence: 400, atomicGroup: 7,
            "Yerel gün sonu raporu görüntüleme.");

        /* ========================================
         * 7 - TARİHSEL SİPARİŞLER
         * ======================================== */

        Required<OrderSequence>("OrderSequences", BootstrapScopeFilter.Manual, sequence: 410, atomicGroup: 8,
            "NE IMultiTenant NE IMultiOrganizationUnit - global filtre YOK, OrganizationUnitId düz " +
            "alandır. Taşınmazsa kutu numarayı sıfırdan üretir ve sipariş numarası ÇAKIŞIR.");

        Required<OrderEntity>("Orders", BootstrapScopeFilter.TenantAndOu, sequence: 420, atomicGroup: 8,
            "Owned çocukları (OrderLine, OrderLineModifierSelection) kökle taşınır; satırın int " +
            "identity kimliği KORUNUR (IDENTITY_INSERT + reseed, bkz. K2).");

        Required<Payment>("Orders", BootstrapScopeFilter.Manual, sequence: 420, atomicGroup: 8,
            "Ayrı tablo, Order'a gerçek FK (REST-217'den beri owned değil); IMultiOrganizationUnit " +
            "taşımaz — kapsam pakete giren siparişler üzerinden kurulur.");

        Required<OrderOwnershipTransfer>("Orders", BootstrapScopeFilter.TenantAndOu, sequence: 430, atomicGroup: 8,
            "REST-295 sahiplik geçmişi.");

        /* ========================================
         * 8 - STOK HAREKETLERİ ve BELGELER
         * ======================================== */

        Required<StockTransaction>("StockTransactions", BootstrapScopeFilter.TenantAndOu, sequence: 440, atomicGroup: 9,
            "Hacim burada. Bakiye-hareket farkı doğrulamada RAPORLANIR, hata değildir.");

        Required<StockCount>("StockDocuments", BootstrapScopeFilter.TenantAndOu, sequence: 450, atomicGroup: 9,
            "Yerel sayım ekranı; owned satırları kökle taşınır.");

        Required<GoodsReceipt>("StockDocuments", BootstrapScopeFilter.TenantAndOu, sequence: 460, atomicGroup: 9,
            "Yerel mal kabul ekranı.");

        Required<ProductionOrder>("StockDocuments", BootstrapScopeFilter.TenantAndOu, sequence: 470, atomicGroup: 9,
            "Yerel üretim ekranı.");

        Required<StockTransfer>("StockTransfers", BootstrapScopeFilter.Manual, sequence: 480, atomicGroup: 9,
            "Global OU filtresi YOK - belge iki şubeyi ilgilendirir (Source/Destination). Yalnız " +
            "kutunun şubesinin taraf olduğu belgeler; karşı şubenin kimliği dışında alanı taşınmaz. " +
            "Negatif izolasyon testi ZORUNLU.");

        Required<PurchaseOrder>("PurchaseOrders", BootstrapScopeFilter.Manual, sequence: 445, atomicGroup: 9,
            "Kapsam matrisinde önce Optional/490 yazılmıştı - YANLIŞTI: GoodsReceipt -> PurchaseOrder " +
            "gerçek bir FK. Zorunlu mal kabul belgesi, bağlı olduğu siparişten önce yazılamaz ve sipariş " +
            "opsiyonel olamaz. Pencere içindekiler + pencere içindeki mal kabullerin gösterdiği eski siparişler.");

        Optional<SupplierReturn>("SupplierReturns", BootstrapScopeFilter.TenantAndOu, sequence: 500, atomicGroup: 9,
            "Tedarikçi iadesi.");

        /* ========================================
         * DIŞARIDA KALANLAR
         * ======================================== */

        Excluded<BranchBox>(
            "Kutu kendi kimliğini DPAPI korumalı identity dosyasından bilir; CredentialHash pakete GİRMEZ.");

        Excluded<BranchBoxEnrollmentToken>(
            "Enrollment token hash'i - güvenlik sınırı.");

        Excluded<DeviceCommand>(
            "Cihaz komut kuyruğu kutuda yereldir ve buluttan çekilmez (bkz. ADR.md).");

        Excluded<SyncCommand>(
            "Kutunun outbox'ı; kutuda üretilir.");

        Excluded<SyncCommandInbox>(
            "Buluta özgü tekilleştirme defteri.");

        Excluded<SyncEventOutbox>(
            "Kutunun olay outbox'ı; kutuda üretilir.");

        Excluded<SyncEventInbox>(
            "Buluta özgü olay gelen kutusu.");

        Excluded<BranchCommand>(
            "Buluttan kutuya komut kuyruğu; bootstrap verisi değil, ayrı teslim kanalıdır.");

        Excluded<BranchCommandInbox>(
            "Kutunun yerel komut tekilleştirme defteri; paketten taşınmaz.");

        Excluded<SyncException>(
            "Buluta özgü replay hata kaydı.");

        Excluded<BranchBootstrapPackage>(
            "Paketin KENDİ kaydı. Pakete kendini koymak, kutuda bulut tarafının üretim defterini " +
            "tutmak demek olurdu; kutu paketi uygular, üretmez.");

        Excluded<BootstrapRun>(
            "Kutunun KENDİ uygulama koşusu ve checkpoint'leri. Paketten gelmez, paket uygulanırken " +
            "ORADA doğar; pakete konması kutunun kendi ilerlemesini dışarıdan almaya çalışması olurdu.");

        Excluded<CatalogSyncState>(
            "Kutu kendi durumunu tutar; bootstrap bitişinde watermark manifestten kurulur, satır kopyalanmaz.");

        Excluded<IdentitySyncState>(
            "CatalogSyncState ile aynı gerekçe.");

        // Yapılandırma kanalının kutu tarafı durumu. Pakete girmemesinin ayrıca
        // KENDİNE ÖZGÜ bir gerekçesi var: satır UYGULANMIŞ ÖZETİ taşıyor ve paketle gelen ayar
        // kümesi ile sürekli kanalın ürettiği küme bire bir aynı olmayabilir (paket üretildiği
        // andaki hâli taşır). Kopyalanan bir özet, kutunun aslında uygulamadığı bir yapılandırmayı
        // "uyguladım" saymasına yol açardı; kanal ilk turunda zaten tam snapshot çeker.
        Excluded<ConfigurationSyncState>(
            "Kutu kendi durumunu tutar; uygulanmış özet kopyalanırsa kutu uygulamadığı yapılandırmayı güncel sanır.");

        Excluded<DefinitionSyncState>(
            "Kutu reçete/tanım watermark'ını yerelde üretir; buluttan taşınmaz.");

        Excluded<SyncChangeOutbox>(
            "REST-328 bulut-local transactional outbox altyapısı; payload içermez ama kutuya kopyalanmaz.");

        Excluded<SyncChangeFeedStream>(
            "REST-328 bulut-local tenant/şube/kanal sayacı; bootstrap verisi değildir.");

        Excluded<SyncChangeFeedEntry>(
            "REST-328 bulut-local tekrar okunabilir teslim günlüğü; kutuya yalnız HTTP sözleşmesiyle gider.");

        Excluded<SyncChangeFeedCheckpoint>(
            "REST-328 bulut-local kutu acknowledgement kaydı; başlangıç paketine giremez.");

        Excluded<SyncChangeFeedInbox>(
            "REST-328 kutu-local idempotency kaydı; başka kutudan veya buluttan taşınamaz.");

        Excluded<OrderLineConsumptionPlan>(
            "Dondurulmuş tüketim planı sipariş satırıyla yerelde üretilir; geçmiş gerçekleri stok hareketlerinde kalır.");

        Excluded<BranchBoxLoginAuditLog>(
            "Bulut denetim geçmişi; kutu kendi izini üretir.");

        Excluded<BranchBoxCutoverAuthorization>(
            "bkz. REST-322 - kiracının host'a verdiği geçiş izni. Tamamen BULUT tarafı bir " +
            "yetki kaydıdır; kutunun ne okuyacağı ne de dayanarak karar vereceği bir şey var.");

        Excluded<BranchBoxLifecycleAuditLog>(
            "bkz. REST-321 - şubenin sahipliğini değiştiren operasyonların BULUT tarafındaki izi. " +
            "Kutuya taşınması anlamsız olurdu: kayıtların tamamı bulutta doğar ve kutunun bunlara " +
            "dayanarak alacağı bir karar yoktur.");

        Excluded<BranchBoxChannelHealth>(
            "bkz. REST-330 - kutunun heartbeat'le bildirdiği kanal sağlığının BULUT projeksiyonu. " +
            "Kaynağı kutunun kendisidir; kutuya geri taşımak kutuya kendi eski raporunu vermek olurdu.");

        Excluded<BranchBoxChannelHealthHistory>(
            "bkz. REST-330 - kanal sağlığı geçmişi; bulutta doğar, kutunun dayanacağı bir karar yoktur.");

        Excluded<BranchBoxRelease>(
            "bkz. REST-331 - filo sürüm kaydı (host). Kutu sürümü kendi aktif release pointer'ından bilir; " +
            "bulutun sürüm kataloğunu taşımak kutuya karar vermeyeceği veri yüklemek olurdu.");

        Excluded<BranchBoxRolloutPlan>(
            "bkz. REST-331 - host'un dağıtım planı; kutu planı değil yalnız kendi hedefini bilir.");

        Excluded<BranchBoxDesiredState>(
            "bkz. REST-331 - kutunun yazılım hedefi kutuya kimlik doğrulamalı ÇEKME ile iner (sıra numaralı); " +
            "pakete kopyalamak eski bir hedefin sırasını kutuya taşıyıp yeni teslimatı reddettirirdi.");

        Excluded<BranchBoxRolloutAuditLog>(
            "bkz. REST-331 - host eylemlerinin bulut tarafındaki izi.");

        Excluded<BranchBoxLanCertificate>(
            "bkz. REST-331 Faz 4 - LAN sertifikasının bulut posta kutusu. Kutunun sertifikası ve özel " +
            "anahtarı kutunun kendi dosyalarındadır; CSR/zincir satırını kopyalamak kutuya karar " +
            "vermeyeceği ve eskiyecek bir talep durumu taşırdı.");

        Excluded<SessionLockAuditLog>(
            "Bulut denetim geçmişi.");

        Excluded<UserSecurityAuditLog>(
            "Bulut denetim geçmişi.");

        Excluded<UserSessionLock>(
            "Canlı durum. Cutover kapalı dönemde yapılır, açık kilit olmaz; kutu temiz başlar ve " +
            "kilidi dinamik claim'den öğrenir.");

        Excluded<StockBatchAllocationSnapshot>(
            "StockBatch'in owned koleksiyonu; kökle birlikte taşınır, ayrı bölüm değildir.");

        Excluded<TenantDomain>(
            "Kiracı adresleme kaydı (subdomain / özel alan adı, REST-235). Kutuda tenant resolver " +
            "YOKTUR - kiracı provizyonda sabitlenir (bkz. ADR.md) - ve kutu LAN'da kendi " +
            "sertifikasıyla çalışır; çözülecek bir alan adı hiç oluşmaz.");

        Validate();
    }

    /// <summary>Bu tip sınıflandırılmış mı. Mimari testin sorduğu soru.</summary>
    public bool IsClassified(Type entityType) => _entries.ContainsKey(entityType);

    public BootstrapEntityRegistration Resolve(Type entityType)
    {
        if (!_entries.TryGetValue(entityType, out var entry))
        {
            throw new BusinessException(SyncErrorCodes.BootstrapSectionNotClassified)
                .WithData("EntityType", entityType.FullName);
        }

        return entry;
    }

    public IReadOnlyCollection<BootstrapEntityRegistration> All => _entries.Values;

    /// <summary>
    /// Pakete girecek kayıtlar, uygulanacakları sırayla. <c>Excluded</c> olanlar burada yoktur.
    /// </summary>
    public IReadOnlyList<BootstrapEntityRegistration> Transferable =>
        _entries.Values
            .Where(x => x.Kind is not (BootstrapSectionKind.Excluded or BootstrapSectionKind.ExternalChannel))
            .OrderBy(x => x.Sequence)
            .ToList();

    /// <summary>Bölüm adına göre gruplanmış görünüm; manifest bölümleri bundan üretilir.</summary>
    public IReadOnlyList<BootstrapSectionView> Sections =>
        Transferable
            .GroupBy(x => x.SectionName)
            .Select(g => new BootstrapSectionView(
                g.Key,
                g.Min(x => x.Sequence),
                g.First().AtomicGroup,
                g.Any(x => x.Kind == BootstrapSectionKind.Required),
                g.OrderBy(x => x.Sequence).ToList()))
            .OrderBy(x => x.Sequence)
            .ToList();

    /* ========================================
     * KAYIT YARDIMCILARI
     * ======================================== */

    private void Required<TEntity>(
        string sectionName, BootstrapScopeFilter filter, int sequence, int atomicGroup, string reason)
        => Add<TEntity>(sectionName, BootstrapSectionKind.Required, filter, sequence, atomicGroup, reason);

    private void Optional<TEntity>(
        string sectionName, BootstrapScopeFilter filter, int sequence, int atomicGroup, string reason)
        => Add<TEntity>(sectionName, BootstrapSectionKind.Optional, filter, sequence, atomicGroup, reason);

    private void DependencyOnly<TEntity>(
        string sectionName, BootstrapScopeFilter filter, int sequence, int atomicGroup, string reason)
        => Add<TEntity>(sectionName, BootstrapSectionKind.DependencyOnly, filter, sequence, atomicGroup, reason);

    private void Excluded<TEntity>(string reason)
        => Add<TEntity>("(excluded)", BootstrapSectionKind.Excluded, BootstrapScopeFilter.Manual, 0, 0, reason);

    /// <summary>
    /// Kutuya ulaşması zorunlu ama başka bir kanalın (kimlik senkronu)
    /// taşıdığı tip. Bölüm adı korunur: kapsam belgesiyle eşleşsin ve kutu "bu tip neden pakette"
    /// sorusuna hangi kanalın sahibi olduğuyla cevap verebilsin.
    /// </summary>
    private void ExternalChannel<TEntity>(string sectionName, string reason)
        => Add<TEntity>(sectionName, BootstrapSectionKind.ExternalChannel, BootstrapScopeFilter.Manual, 0, 0, reason);

    private void Add<TEntity>(
        string sectionName,
        BootstrapSectionKind kind,
        BootstrapScopeFilter filter,
        int sequence,
        int atomicGroup,
        string reason)
    {
        var type = typeof(TEntity);

        if (_entries.ContainsKey(type))
        {
            throw new InvalidOperationException(
                $"Bootstrap kapsamında aynı entity iki kez sınıflandırılmış: {type.FullName}");
        }

        _entries.Add(type, new BootstrapEntityRegistration(
            type, sectionName, kind, filter, sequence, atomicGroup, reason));
    }

    /// <summary>
    /// Kayıt defterinin kendi tutarlılığı. <see cref="SyncReplayRegistry"/> gibi ctor'da patlar:
    /// tutarsız bir kapsam tanımıyla host açılmamalıdır.
    /// </summary>
    private void Validate()
    {
        foreach (var entry in _entries.Values)
        {
            if (entry.Reason.IsNullOrWhiteSpace())
            {
                throw new InvalidOperationException(
                    $"Bootstrap sınıflandırmasının gerekçesi yok: {entry.EntityType.FullName}");
            }

            // Pakete girmeyen tipler (dışlanan ya da başka kanalın taşıdığı) sıra numarası taşımaz.
            if (entry.Kind is BootstrapSectionKind.Excluded or BootstrapSectionKind.ExternalChannel)
            {
                if (entry.Sequence != 0 || entry.AtomicGroup != 0)
                {
                    throw new InvalidOperationException(
                        $"Dışarıda bırakılan entity sıra numarası taşıyamaz: {entry.EntityType.FullName}");
                }

                continue;
            }

            if (entry.Sequence <= 0 || entry.AtomicGroup <= 0)
            {
                throw new InvalidOperationException(
                    $"Pakete giren entity'nin sırası ve atomik grubu olmalı: {entry.EntityType.FullName}");
            }
        }

        // Bir bölümün parçaları aynı atomik grupta olmak ZORUNDA: yarısı bir transaction'da,
        // yarısı diğerinde uygulanan bir bölüm, doğrulamada "tamamlandı" görünüp FK olarak yarım
        // kalabilirdi.
        foreach (var group in Transferable.GroupBy(x => x.SectionName))
        {
            if (group.Select(x => x.AtomicGroup).Distinct().Count() > 1)
            {
                throw new InvalidOperationException(
                    $"'{group.Key}' bölümünün parçaları farklı atomik gruplara dağılmış.");
            }
        }

        // Atomik grup sırası, bölüm sırasıyla aynı yönde ilerlemeli; aksi hâlde FK bağımlılığı
        // olan bir grup kendinden önce gelen bir gruptan sonra uygulanırdı.
        var groupOrder = Transferable
            .GroupBy(x => x.AtomicGroup)
            .OrderBy(g => g.Key)
            .Select(g => g.Min(x => x.Sequence))
            .ToList();

        for (var i = 1; i < groupOrder.Count; i++)
        {
            if (groupOrder[i] < groupOrder[i - 1])
            {
                throw new InvalidOperationException(
                    "Atomik grup sırası bölüm sırasıyla çelişiyor; FK bağımlılık grafiği bozulur.");
            }
        }
    }
}

/// <summary>Tek bir entity'nin kapsam sınıflandırması.</summary>
public sealed record BootstrapEntityRegistration(
    Type EntityType,
    string SectionName,
    BootstrapSectionKind Kind,
    BootstrapScopeFilter Filter,
    int Sequence,
    int AtomicGroup,
    string Reason);

/// <summary>Manifest bölümüne karşılık gelen gruplanmış görünüm.</summary>
public sealed record BootstrapSectionView(
    string Name,
    int Sequence,
    int AtomicGroup,
    bool IsRequired,
    IReadOnlyList<BootstrapEntityRegistration> Entities);
