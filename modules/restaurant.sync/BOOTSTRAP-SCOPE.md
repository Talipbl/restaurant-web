# BranchBootstrapPackage — veri kapsam matrisi (REST-319)

> **Kanonik kaynak koddur.** Sınıflandırmanın zorlayıcı hâli
> `Restaurant.Sync.Domain/Bootstrap/BootstrapSectionRegistry.cs`'tedir (bulut exporter'ı ve
> kutu importer'ı aynı defteri kullanır; kutuda **izin listesi**dir) ve
> `BootstrapSectionRegistry_Tests.Every_entity_must_be_classified` sınıflandırılmamış
> entity'de kırılır. Bu dosya matrisin **gerekçe kaydıdır**: hangi kararın neden verildiği
> koddan okunamaz. İkisi ayrışırsa kod haklıdır, bu dosya güncellenir.

Kapsam **default-deny**'dir: burada sınıflandırılmamış bir entity pakete girmez ve
registry testi kırmızıya döner.

## Sınıflandırma sözlüğü

| Sınıf | Anlamı |
| --- | --- |
| `Required` | Zorunlu bölüm. Uygulanıp doğrulanmadan kutu `Ready` olamaz. |
| `Optional` | Yerel ekranı zenginleştirir; eksikliği `Ready`'yi engellemez. |
| `DependencyOnly` | Kendi başına bölüm değil; yalnız başka bir bölümün bağımlılık kapanışı kadar taşınır. |
| `Excluded` | Pakete hiçbir koşulda girmez. |
| `ExternalChannel` | Kutuya ulaşması zorunlu ama pakete girmez: kimlik veya katalog kanalı tam snapshot olarak taşır. Pakette görülürse kutu reddeder; Ready kapısı ilgili kanalın tamamlandığını ister. |

Filtre sütunu paketin **hangi satırları seçtiğini** söyler. `TenantAndOu` global query
filtresine güvenebilir; `Manual` yazan yerlerde entity'nin global filtresi **yoktur** veya
yetmez, filtre bölüm tanımında elle yazılır ve negatif izolasyon testi zorunludur.

`Pencere` sütunu K6 kararıdır: katalog/tanım verisi tam taşınır, operasyonel geçmiş
yapılandırılabilir pencereyle (varsayılan 12 ay) taşınır.

---

## 1. Kimlik ve şube bağlamı

| Entity / tablo | Sınıf | Filtre | Pencere | Not |
| --- | --- | --- | --- | --- |
| `AbpTenants` (kendi kiracısı) | `Required` | `Manual` | Tam | Yalnız tek satır. Bağlantı dizesi ve host yönetim alanları **taşınmaz**. |
| `OrganizationUnit` | `ExternalChannel` | — | Tam | Kutunun şubesi + kök zincirindeki üst OU'lar. Kardeş şubeler girmez. |
| `IdentityUser` (+ `Roles`, `OrganizationUnits`) | `ExternalChannel` | — | Tam | Mevcut Identity kanalının kapsamı. Parola hash'i taşınmaz (ADR 2026-09-03). |
| `IdentityRole` | `ExternalChannel` | — | Tam | Tam küme aynalanır — damga yok, delta kurulamaz. |
| `PermissionGrant` | `ExternalChannel` | — | Tam | Tam küme aynalanır (aynı gerekçe). |
| `UserPin` | `ExternalChannel` | — | Tam | PIN hash projeksiyonu; kesintide yerel giriş buna dayanır. |
| `Setting` | `Required` | `Manual` | Tam | **Yeni bölüm** — bugün hiçbir kanalda taşınmıyor. Yalnız bu kiracının (`T`) ve bizim modüllerin önekleri (`Devices.`, `Inventory.`, `Order.`, `Product.`, `Recipe.`, `Shared.`); kiracı ayarlarında sır olabilir, global (`G`) ayarlar host verisidir. |
| `FeatureValue` | `Required` | `Manual` | Tam | **Yeni bölüm**. Kiracı seviyesi. |
| `BranchSecuritySettings` | `Required` | `TenantOnly` | Tam | Şube güvenlik davranışı. |
| `BranchDaySettings` | `Required` | `TenantOnly` | Tam | Gün açılış/kapanış davranışı. |
| `BranchOperationState` | `Required` | `Manual` | Tam | Guard kaynağı; PK'nın kendisi şube kimliğidir. Cutover kilidi bayrağı **kutuya çözülmüş hâlde** iner. |
| `IdentityUserToken` / `Login` / `Claim` | `Excluded` | — | — | Bulut oturum artefaktları; kutu kendi çerezini verir. |
| OpenIddict tabloları | `Excluded` | — | — | Kutuda OIDC sunucusu yok. |
| `AbpTenantConnectionStrings` | `Excluded` | — | — | Bulut altyapısı. |
| `UserSessionLock` | `Excluded` | — | — | Canlı durum. Cutover kapalı dönemde yapılır, açık kilit olmaz; kutu temiz başlar ve kilidi dinamik claim'den öğrenir. |
| `TenantDomain` | `Excluded` | — | — | Kiracı adresleme (subdomain/özel alan adı, REST-235). Kutuda tenant resolver yok ve LAN'da kendi sertifikasıyla çalışır. |

## 2. Katalog

Katalog verisi bootstrap paketine girmez; mevcut katalog kanalı ilk kurulumda tam snapshot
olarak son sayfaya kadar çalıştırılır. `ProductCostSnapshot` katalog tanımı değil, tarihsel
maliyet verisi olduğu için paket içinde ayrı ve opsiyonel kalır.

| Entity | Sınıf | Filtre | Pencere | Not |
| --- | --- | --- | --- | --- |
| `ProductCategory` | `ExternalChannel` | — | Tam | Soft-delete edilmişler **dahil**. |
| `Product` | `ExternalChannel` | — | Tam | Soft-delete dahil (geçmiş sipariş okunabilsin). |
| `ProductVariant` | `ExternalChannel` | — | Tam | Ürün aggregate'i içinde. |
| `ProductVariantPrice` | `ExternalChannel` | — | Tam | Şubeye daraltılmış fiyat. |
| `ProductBarcode` | `ExternalChannel` | — | Tam | |
| `ProductOrganizationUnit` | `ExternalChannel` | — | Tam | Şube uygunluğu; maliyet alanları taşınmaz. |
| `ProductModifierGroupAssignment` | `ExternalChannel` | — | Tam | Ürün aggregate'i içinde. |
| `ProductComponent` | `ExternalChannel` | — | Tam | Kombo/bileşen çözümü; varyant içinde taşınır. |
| `ModifierGroup`, `ModifierOption` | `ExternalChannel` | — | Tam | |
| `ModifierOptionOrganizationUnit` | `ExternalChannel` | — | Tam | Şubeye daraltılmış uygunluk ve ek ücret. |
| `ModifierIngredientDelta` | `ExternalChannel` | — | Tam | Seçenek içinde taşınır; stok çözümü buna bağlı. |
| `Menu`, `MenuItem` | `ExternalChannel` | — | Tam | Owned çocukları kökle bütün olarak taşınır. |
| `MenuOrganizationUnit`, `MenuSalesChannel` | `ExternalChannel` | — | Tam | Katalog kanalı şubeye uygulanabilirliği çözer. |
| `Campaign` + owned çocukları | `ExternalChannel` | — | Tam | Katalog kanalı şubeye uygulanabilirliği çözer. |
| `Department` | `ExternalChannel` | — | Tam | Yalnız bu şubeninkiler. |
| `Table` | `ExternalChannel` | — | Tam | Yalnız bu şubeninkiler. |
| `ProductCostSnapshot` | `Optional` | `TenantAndOu` | 12 ay | Satır maliyeti `OrderLine.UnitCost`'ta zaten donmuş; yalnız maliyet ekranı için. |

## 3. Reçete

| Entity | Sınıf | Filtre | Pencere | Not |
| --- | --- | --- | --- | --- |
| `Recipe` + `RecipeItem` + `RecipeSubRecipe` | `Required` | `TenantOnly` | Tam | Soft-delete dahil. |
| `RecipeOrganizationUnit` | `Required` | `Manual` | Tam | Owned; kendi şubesine daraltılır. |
| `RecipeVersion` + `RecipeVersionItem` + `RecipeVersionSubRecipe` | `Required` | `TenantOnly` | Tam | **Tarihsel siparişin hangi reçete sürümüyle üretildiği** buna bağlı; pencerelenirse eski sipariş çözülemez. |

## 4. Stok

| Entity | Sınıf | Filtre | Pencere | Not |
| --- | --- | --- | --- | --- |
| `IngredientDefinition` | `Required` | `TenantOnly` | Tam | Kiracı geneli tanım. |
| `Ingredient` | `Required` | `TenantAndOu` | Tam | **Güncel bakiye otoritatif taşınır**, hareketten yeniden hesaplanmaz. |
| `StockBatch` (+ `StockBatchAllocationSnapshot`) | `Required` | `TenantAndOu` | Tam | Açık partiler tam; kapanmışlar pencereye tabi. |
| `StockTransaction` | `Required` | `TenantAndOu` | 12 ay | Hacim burada. Bakiye–hareket farkı doğrulamada raporlanır, hata değildir. |
| `StockCount` + `StockCountLine` | `Required` | `TenantAndOu` | 12 ay | Yerel sayım ekranı. |
| `GoodsReceipt` + `GoodsReceiptLine` | `Required` | `TenantAndOu` | 12 ay | Yerel mal kabul ekranı. |
| `ProductionOrder` + `ProductionOrderLine` | `Required` | `TenantAndOu` | 12 ay | Yerel üretim ekranı. |
| `StockTransfer` + `StockTransferLine` | `Required` | `Manual` | 12 ay | ⚠️ **Global OU filtresi YOK** — belge iki şubeyi ilgilendirir. Yalnız kutunun şubesinin kaynak **veya** hedef olduğu belgeler; karşı şubenin kimliği/adı dışında hiçbir alanı taşınmaz. Negatif izolasyon testi zorunlu. |
| `IngredientCostHistory` | `Optional` | `TenantAndOu` | 12 ay | Maliyet grafiği. |
| `Supplier`, `SupplierIngredient` | `DependencyOnly` | `TenantOnly` | Tam | Taşınan belgelerin ve hammaddelerin gösterdiği tedarikçiler: `PurchaseOrder.SupplierId`, `SupplierReturn.SupplierId` **ve** `Ingredient.PreferredSupplierId` — üçü de gerçek FK; sonuncusu matrisin ilk hâlinde atlanmıştı. |
| `PurchaseOrder` + `PurchaseOrderLine` | `Required` | `Manual` | 12 ay + kapanış | ⚠️ **Düzeltildi (Faz 5):** ilk hâli `Optional`/sıra 490 idi — yanlıştı. `GoodsReceipt → PurchaseOrder` gerçek FK; zorunlu mal kabul, siparişinden önce yazılamaz. Sıra 445 (`StockDocuments`'tan önce). Pencere içindekiler + pencere içindeki mal kabullerin gösterdiği eski siparişler. |
| `SupplierReturn` + `SupplierReturnLine` | `Optional` | `TenantAndOu` | 12 ay | `SupplierReturn → GoodsReceipt` gerçek FK: iade, mal kabulü pakete girdiyse girer. |

## 5. Tarihsel operasyonlar

| Entity | Sınıf | Filtre | Pencere | Not |
| --- | --- | --- | --- | --- |
| `Order` | `Required` | `TenantAndOu` | 12 ay | Yalnız **kapanmış** siparişler; cutover açık sipariş varken reddedilir. |
| `OrderLine` | `Required` | `Manual` | 12 ay | Owned, `int` identity. **`Id` korunur** (K2): `StockTransaction.OrderLineId` ve REST-299 eşlemesi ona başvuruyor. Yazımda `IDENTITY_INSERT` + reseed — kural bölüme özel değil, genel yazım yolunda (`BootstrapIdentityInsert`) ve identity'li diğer owned tabloları (satın alma/mal kabul/sayım/transfer/üretim/iade satırları, birim çevrimleri) da kapsıyor. |
| `OrderLineModifierSelection` | `Required` | `Manual` | 12 ay | Owned **value object**; identity YOK, anahtar `(OrderLineId, Position)` (REST-319). |
| `Payment` | `Required` | `Manual` | 12 ay | Owned **değil** (REST-217): kendi tablosu ve Order'a gerçek FK'sı var, ayrı kümeyle ama aynı pencerenin siparişlerine bağlı taşınır. `IMultiOrganizationUnit` taşımaz. |
| `OrderOwnershipTransfer` | `Required` | `TenantAndOu` | 12 ay | REST-295 sahiplik geçmişi. |
| `OrderSequence` | `Required` | `Manual` | Tam | ⚠️ **Ne `IMultiTenant` ne `IMultiOrganizationUnit`** — global filtre yok, `OrganizationUnitId` düz alan. Elle filtre şart. Taşınmazsa kutu sipariş numarasını sıfırdan üretir ve **numara çakışır**. |
| `BusinessDay` | `Required` | `TenantAndOu` | 12 ay | Yalnız kapanmış günler. |
| `CashSession` | `Required` | `TenantAndOu` | 12 ay | Yalnız kapanmış oturumlar. |
| `CashMovement` | `Required` | `TenantAndOu` | 12 ay | |
| `DayEndReport` | `Optional` | `TenantAndOu` | 12 ay | Yerel gün sonu raporu görüntüleme. |

## 6. Cihaz

| Entity | Sınıf | Filtre | Pencere | Not |
| --- | --- | --- | --- | --- |
| `HardwareTerminal` | `Required` | `TenantAndOu` | Tam | Kutu terminalleri yönetir; `OrderSequence.TerminalId` buna bağlı. |
| `Device` | `Required` | `TenantAndOu` | Tam | Yazıcı/çekmece/ödeme cihazı. ⚠️ Tip `HardwareTerminal.cs`'in **içinde** tanımlı — dosya adına bakan envanter atlar. |
| `TenantProfile` | `Optional` | `TenantOnly` | Tam | İşletme kimliği; bugün yalnız bulut ekranında, fiş başlığı (E4) geldiğinde kutuda gerekecek. |
| `BranchBox` | `Excluded` | — | — | Kutu kendi kimliğini DPAPI korumalı identity dosyasından bilir. `CredentialHash` pakete **girmez**. |
| `BranchBoxEnrollmentToken` | `Excluded` | — | — | Güvenlik sınırı. |
| `DeviceCommand` | `Excluded` | — | — | Kuyruk; kutuda üretilir. |

## 7. Senkron ve altyapı — tamamı dışarıda

| Entity / tablo | Sınıf | Gerekçe |
| --- | --- | --- |
| `SyncCommand` (outbox) | `Excluded` | Kutuda üretilir. |
| `SyncCommandInbox` | `Excluded` | Buluta özgü tekilleştirme defteri. |
| `SyncException` | `Excluded` | Buluta özgü. |
| `CatalogSyncState`, `IdentitySyncState` | `Excluded` | Kutu kendi durumunu tutar; bootstrap bitişinde watermark **paketin manifestinden** kurulur, satır kopyalanmaz. |
| `BranchBootstrapPackage` | `Excluded` | Paketin kendi kaydı; kutu paketi uygular, üretmez. |
| `BootstrapRun` (+ `BootstrapCheckpoint`) | `Excluded` | Kutunun kendi uygulama koşusu ve ilerlemesi; paketten gelmez, uygulanırken orada doğar. |
| `BranchBoxLoginAuditLog`, `SessionLockAuditLog`, `UserSecurityAuditLog` | `Excluded` | Bulut denetim geçmişi; kutu kendi izini üretir. |
| `AbpAuditLogs`, `AbpBackgroundJobs`, BlobStoring tabloları | `Excluded` | Çerçeve/altyapı. |
| Başka şube veya başka kiracıya ait **her** satır | `Excluded` | Güvenlik sınırı. İhlali **P0**. |

---

## Bölüm sırası (FK bağımlılık grupları)

Import bölümleri bu sırayla uygular. Grup bir transaction sınırı değildir, yalnız sıranın
anahtarıdır: her bölüm kutunun parti boyutuna göre (varsayılan 2.000 kök kayıt,
`BranchBox:Bootstrap:PartitionSize`) partiler hâlinde, her parti kendi transaction'ında yazılır.
Kök kayıt bağlı kayıtlarıyla (siparişte satırlar, ödemeler, sahiplik geçmişi) aynı partide kalır.
Kesintiden sonra kutu son commit edilen partiden sonrakinden devam eder. Karar:
`docs/decisions/0013-baslangic-paketi-kok-gruplu-akis.md`.

1. Kiracı → OrganizationUnit → Setting/FeatureValue
2. IdentityRole → PermissionGrant → IdentityUser (+ rol/OU üyelikleri) → UserPin
3. Şube ayarları (`BranchSecuritySettings`, `BranchDaySettings`, `BranchOperationState`) → `HardwareTerminal`
4. `ProductCategory` → `Product` → `ProductVariant` → fiyat/barkod/OU → modifiye → menü → kampanya → `Department` → `Table`
5. `IngredientDefinition` → `Supplier`/`SupplierIngredient` → `Ingredient` → `StockBatch`
6. `Recipe`/`RecipeVersion` aileleri (ürün ve hammadde hazır olduktan sonra)
7. `BusinessDay` → `CashSession` → `CashMovement`
8. `OrderSequence` → `Order` (+ owned çocukları) → `OrderOwnershipTransfer`
9. `StockTransaction` → `StockCount`/`GoodsReceipt`/`ProductionOrder`/`StockTransfer` → opsiyonel bölümler

## Yeni entity eklerken

Registry'ye sınıflandırma yazılmadan test geçmez. Sınıflandırırken üç soruyu ayrı ayrı
cevapla — üçü aynı şey değildir:

1. Entity'nin **global query filtresi** kapsamı gerçekten veriyor mu? `IMultiOrganizationUnit`
   yoksa (`OrderSequence`, `StockTransfer`, `Payment`, `BranchOperationState`) filtre `Manual`'dır.
2. Kutunun **yerel ekranı** bu kaydı gösteriyor mu, yoksa yalnız bulut portalı mı?
3. Bağımlılık kapanışı bu kaydı **başka bir kiracının/şubenin** satırına götürüyor mu?
   Götürüyorsa taşınacak alan kümesi daraltılır.
