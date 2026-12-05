# Kutu / bulut işlem matrisi — analiz taslağı

> Durum: **K1, K2, K3 onaylandı — hepsinde (a)** (Talip, 2026-10-04). K1'e ek: tüketim planı
> kutunun reçete sürümüyle sabitlenir. Jira: K1 → REST-341 (yeniden yazıldı), K2 → REST-344, K3 → REST-345 (REST-341'i bloklar).
> Tetikleyen: REST-341.
> Kaynak: kod envanteri (`modules/*/…Application/Services/*AppService.cs` içindeki 366 public
> metot, `*.BranchBox.HttpApi` controller'larının fiilen çağırdığı metotlar, `[SyncCommand]`
> öznitelikleri) ile `KUTU-REHBERI.md` §8, `INVENTORY-AUTHORITY.md`, `BOOTSTRAP-SCOPE.md`,
> `DEFINITION-SYNC.md`. `restaurant.device` ve `restaurant.sync` kanal altyapısıdır, bu matrisin
> dışındadır.

## 1. Sınıflar

Her işlem tam olarak bir sınıfa girer. Sınıfı belirleyen soru şudur: **bu verinin yazma otoritesi
kimde?** "Nerede çalışır" sorusu bunun sonucudur.

| Kod | Ad | Akış | İnternetsiz çalışır mı |
|---|---|---|---|
| **K** | Şube yazar | Kutuda çalışır → outbox → bulutta replay | Evet |
| **K→B** | Bulut başlatır, şube yürütür | Portal `BranchCommand` bırakır → kutu çalıştırır → replay | Kuyrukta bekler |
| **KY** | Kutu-yerel | Yalnız kutuda; buluta gitmez | Evet |
| **B↓** | Bulut yazar, kutu ayna tutar | Bulutta çalışır → kanal ile kutuya iner, kutuda salt okunur | Okuma evet, yazma hayır |
| **B** | Yalnız bulut | Kutuda yayınlanmaz | Hayır |

**Türetilmiş etkiler** ayrı bir sınıf değildir. Bir K komutunun yan etkisi (stok tüketimi, maliyet,
gün sonu raporu) komutla birlikte **her iki tarafta** oluşur (`ReplayBehavior.Preserve`).
Bir tarafta bastırılan türetilmiş etki o taraftaki veriyi kalıcı olarak ayrıştırır (bkz. K1).

**Sınıf seçme kuralları** (sırayla):

1. İşlem fiziksel dünyaya dokunuyor ya da müşterinin önünde gerçekleşiyorsa (satış, ödeme, kasa,
   mal kabul, sayım) → **K**.
2. Korunan kural kiracı geneliyse ya da şubeler arasıysa (fiyat, reçete, tanım, kullanıcı) →
   **B↓**. Kutunun ihtiyaç duyduğu her B↓ verisinin bir **aşağı kanalı** olmak zorundadır.
   Kanalı olmayan veri kutuda bootstrap anındaki hâlinde donar.
3. Başka hiçbir taraf okumuyorsa (oturum kilidi, seçili şube) → **KY**.
4. Kalan her şey (kiracı yönetimi, raporlama, sahiplik devri) → **B**.

## 2. Modül özetleri

Sayılar yazma işlemleridir; okumalar her iki tarafta kendi kapsamıyla çalışır.

### Sipariş (`restaurant.order`) — model sağlam

| İşlem grubu | Sınıf | Bugün |
|---|---|---|
| Sipariş yaşam döngüsü: aç, satır ekle/çıkar, mutfağa gönder, hazırla, teslim, iptal, ikram, zayi, indirim, ödeme, kapat (16) | K | ✅ hepsi `[SyncCommand]` |
| `TransferOwnership` | B | ✅ |
| Masa tanımı (3) | B↓ katalog | ✅ |
| Sipariş raporları | okuma, her iki taraf | ✅ |
| **Türetilmiş: stok tüketimi** (fire, void, waste) | — | ⚠ **K1** |

### Shared — model sağlam

| İşlem grubu | Sınıf | Bugün |
|---|---|---|
| İş günü aç/kapat, kasa aç/kapat/hareket (5) | K | ✅ |
| Oturum kilidi, seçili şube (4) | KY | ✅ |
| İş günü ve şube güvenlik ayarları (2) | B↓ yapılandırma | ✅ |
| PIN belirleme/değiştirme/sıfırlama (3) | B↓ kimlik | ✅ (PIN kutuda değiştirilemez; bilinçli) |
| Onboarding, kiracı profili/alan adı, organizasyon birimi, parola sıfırlama, gün sonu raporu yeniden üretimi (~26) | B | ✅ |

### Ürün / katalog (`restaurant.product`) — model sağlam

| İşlem grubu | Sınıf | Bugün |
|---|---|---|
| Ürün, varyant, fiyat, barkod, kategori, departman, menü, kampanya, modifiye grubu yönetimi (~51) | B↓ katalog | ✅ |
| Ürün ayarları | B↓ yapılandırma | ✅ |
| Varyantın stok bağlantısı alanları | B↓ katalog | ⚠ snapshot DTO'sunda yok (K1'e bağlı) |

### Reçete (`restaurant.recipe`) — model sağlam

| İşlem grubu | Sınıf | Bugün |
|---|---|---|
| Reçete yönetimi, sürümler, şube ataması, maliyetten ürüne yazma (7) | B↓ tanım | ✅ |

### Envanter (`restaurant.inventory`) — **sorunların toplandığı modül**

| İşlem grubu | Sınıf | Bugün |
|---|---|---|
| Mal kabul, sayım (5), manuel hareket, transfer (4), tedarikçi iadesi, üretim (13) | K + K→B | ✅ `[SyncCommand]`, portal için `BranchCommand` |
| Hammadde **tanımı** (`IngredientAppService`: tanım, birim dönüşümü, alerjen) | B↓ tanım | ✅ |
| Envanter ayarları | B↓ yapılandırma | ✅ |
| Sipariş önerisi | B | ✅ |
| **Satınalma siparişi** yaşam döngüsü (12) | B / gönderimden sonra K→B | ✅ **K2** — tanım kanalıyla iner (spec 0005, ADR 0011) |
| **Tedarikçi**, tedarikçi-hammadde (8) | B↓ | ✅ **K2** — tanım kanalıyla iner (spec 0005) |
| **Şube stok kartı** (`Ingredient`: bakiye + kart) | iki yazar | ⚠ **K3** |

## 3. Karar noktaları

Matrisin geri kalanı mevcut kodla ve ADR ile uyumlu; karar gerektiren üç nokta var.

### K1 — Satışın stok etkisi nerede oluşur? (REST-341)

REST-341'in kararı: tüketim yalnız bulutta oluşur. Ancak sayım kutuda çalışıyor (K) ve teorik
stoğu **kutudaki** bakiyeden okuyor (`StockCountAppService.SetLineActualQuantityAsync`).
Kutudaki bakiye satışları görmezse sayım farkı yanlış çıkar. Replay'de bulut teorik değeri kendi
bakiyesinden yeniden okur, `ValidateResult` bu alanı karşılaştırmadığı için ret de gelmez.
Sonuç: iki taraf **sessizce** ayrışır.

- **(a) Önerilen:** tüketim iki tarafta da oluşur. Varyant snapshot DTO'suna üç stok bağlantısı
  alanı eklenir; replay'de yeterlilik kontrolü engellemez, uyarı üretir.
- (b) Tüketim yalnız bulutta oluşur; o zaman sayım ve mal kabul da kutudan çıkar
  (ADR 2026-09-18 / REST-329 geri alınır), kutudaki stok ekranları kapanır.

### K2 — Satınalma siparişi ve tedarikçi kutuya nasıl iner?

Mal kabul kutuda çalışıyor ve sipariş satırına yazıyor
(`purchaseOrder.RegisterGoodsReceiptLine`, `GoodsReceiptAppService.CreateAsync`). Ancak
`PurchaseOrder` ve `Supplier` yalnız **bootstrap paketiyle** taşınıyor; sonrasında hiçbir kanal
onları kutuya indirmiyor. Kutu aktive olduktan sonra bulutta "gönderildi" yapılan sipariş kutuda
yok, dolayısıyla **kutuda mal kabul edilemez**. Ayrıca sipariş tek satırda iki yazara sahip: bulut
(satırlar, onay, gönderim, iptal) ve kutu (teslim alınan miktar).

- **(a) Önerilen:** sipariş ve tedarikçi tanım kanalına eklenir (B↓). Yazma otoritesi duruma göre
  bölünür: `Sent`'e kadar bulut, `Sent` sonrasında teslim alma tarafı şube olgusudur. Bulutta
  `Sent` sonrası yalnız iptal kalır; iptal, kutuya `BranchCommand` olarak gider, böylece
  "iptal edilmiş siparişe mal kabul" yarışı tek yazarda çözülür.
- (b) Mal kabul siparişten bağımsızlaşır (siparişsiz mal kabul); siparişle eşleştirme bulutta,
  replay sonrasında yapılır.

### K3 — Şube stok kartının (`Ingredient`) kimliği kimin?

Stok kartı ilk hareketle `InventoryManager.GetOrCreateIngredientAsync` içinde
`GuidGenerator.Create()` ile **rastgele kimlikle** oluşturuluyor. Bu hem kutuda hem bulut
replay'inde ayrı ayrı oluyor. Bootstrap sonrasında ilk kez kullanılan bir hammadde için iki
tarafta **farklı kimlikli** iki kart doğar. Kartı kimliğiyle gösteren sonraki komutlar
(`SetStockCountLine(id, ingredientId)`) bulutta kaydı bulamaz ve kalıcı olarak reddedilir.
*Bu bulgu kod okumasından çıktı; sahada ya da testte doğrulanmadı.*

- **(a) Önerilen:** kart kimliği `(IngredientDefinitionId, OrganizationUnitId)` çiftinden
  deterministik olarak türetilir. İki taraf aynı kimliği üretir, yeni kanal gerekmez.
- (b) Kart yalnız bulutta oluşur ve kutuya iner. Kutu internetsizken yeni hammaddeyle hareket
  yapamaz.

## 4. Kararı gerektirmeyen ama kayda geçmesi gereken notlar

- **"Ürün tükendi" işareti yok.** `ProductAvailability` şube ataması yapar, servis içinde
  "tükendi" demez. Bu bir şube kararıdır ve internetsiz çalışmalıdır (K ya da KY). Bugün özellik
  olarak yok; eklenirse bu matrise göre sınıflandırılır.
- **PIN kutuda değiştirilemez.** PIN'i olmayan kullanıcı kutuda giriş yapamaz; ilk PIN bulutta
  belirlenmelidir. Kurulum kontrol listesine girmeli.
- **Kiracı profilinin kutuya inen kanalı yok** (yalnız bootstrap). Fiş başlığı (REST-285)
  geldiğinde B↓ kanalına alınmalı.

## 5. Kutunun yazdığı aggregate'ler ve olay tipleri

ADR 0012'ye göre kutu, yazdığı aggregate'in durumunu olay olarak gönderir. Aşağıdaki tablo,
Ek'teki `K → replay` satırlarının hangi aggregate'e yazdığını ve o aggregate'in olay tipini
gösterir. Kaynak koddur: kutu işlemlerinin `[SyncCommand]` işaretindeki aggregate tipi
`SyncEventCommandMap` ile olay tipine eşlenir ve `SyncEventRegistryCoverage_Tests` her işaretin
eşlendiğini doğrular. Bu tablo belge amaçlıdır; test onu okumaz.

| Komuttaki aggregate tipi | Yazan servisler | Olay tipi | Not |
|---|---|---|---|
| `Order` | Order (16 işlem) | `Order`, `Payment` | Ödeme ayrı tabloda durduğu için ayrı olay tipidir |
| `BusinessDay` | BusinessDay | `BusinessDay` | |
| `CashSession` | CashSession | `CashSession`, `CashMovement` | Kasa hareketi ayrı aggregate'tir |
| `GoodsReceipt` | GoodsReceipt | `GoodsReceipt` | |
| `ProductionOrder` | ProductionOrder | `ProductionOrder` | |
| `StockCount` | StockCount | `StockCount` | |
| `StockTransactionBatch` | StockTransaction | `StockTransaction` | Toplu komut, olay satır başına |
| `StockTransfer` | StockTransfer | `StockTransfer` | İki şube yazar (bekleyen bulgu B13) |
| `SupplierReturn` | SupplierReturn | `SupplierReturn` | |
| `PurchaseOrder` | PurchaseOrder (2 işlem) | — | İstisna: otorite duruma göre değişir (ADR 0011, bekleyen bulgu B11) |

## Ek — Yazma işlemlerinin metot düzeyinde dökümü

Betikle üretildi (okumalar çıkarıldı). `K → replay` satırları `[SyncCommand]` taşıyanlardır
(34 adet, `KUTU-REHBERI.md` §8.3 ile aynı sayı).

### Sipariş

| Servis | İşlem | Sınıf | Yetki |
|---|---|---|---|
| Order | `Create` | K → replay | Orders.Create |
| Order | `UpdateServiceContext` | K → replay | Orders.Create |
| Order | `AddLine` | K → replay | Orders.AddLine |
| Order | `RemoveLine` | K → replay | Orders.RemoveLine |
| Order | `Close` | K → replay | Orders.Close |
| Order | `Cancel` | K → replay | Orders.Cancel |
| Order | `FireLines` | K → replay | Orders.FireToKitchen |
| Order | `StartPreparingLines` | K → replay | Orders.MarkReady |
| Order | `MarkLinesReady` | K → replay | Orders.MarkReady |
| Order | `MarkLinesDelivered` | K → replay | Orders.MarkDelivered |
| Order | `DeliverLinesDirectly` | K → replay | Orders.DeliverDirectly |
| Order | `VoidLine` | K → replay | Orders.Void |
| Order | `CompLine` | K → replay | Orders.Comp |
| Order | `WasteLine` | K → replay | Orders.Waste |
| Order | `AddPayment` | K → replay | Orders.TakePayment |
| Order | `ApplyDiscount` | K → replay | Orders.ApplyDiscount |
| Order | `TransferOwnership` | B — yalnız bulut | Orders.TransferOwnership |
| Table | `Create` | B↓ (katalog / tanım / yapılandırma) | Tables.Create |
| Table | `Update` | B↓ (katalog / tanım / yapılandırma) | Tables.Update |
| Table | `Delete` | B↓ (katalog / tanım / yapılandırma) | Tables.Delete |

### Shared (gün, kasa, kimlik, kiracı)

| Servis | İşlem | Sınıf | Yetki |
|---|---|---|---|
| BranchSecuritySettings | `UpdateSettings` | B↓ (katalog / tanım / yapılandırma) | SessionLock.ManageSettings |
| BusinessDay | `Open` | K → replay | BusinessDay.Open |
| BusinessDay | `Close` | K → replay | BusinessDay.Close |
| BusinessDay | `UpdateSettings` | B↓ (katalog / tanım / yapılandırma) | BusinessDay.ManageSettings |
| CashSession | `Open` | K → replay | CashSessions.Open |
| CashSession | `Close` | K → replay | CashSessions.Close |
| CashSession | `AddMovement` | K → replay | CashSessions.RecordMovement |
| DayEndReport | `Regenerate` | B — yalnız bulut | DayEndReports.Regenerate |
| Onboarding | `SetPassword` | B — yalnız bulut | — |
| Onboarding | `SaveContact` | B — yalnız bulut | — |
| Onboarding | `SaveBusiness` | B — yalnız bulut | — |
| Onboarding | `AcceptTerms` | B — yalnız bulut | — |
| Onboarding | `SetPin` | B — yalnız bulut | — |
| Onboarding | `CreateFirstBranch` | B — yalnız bulut | — |
| Onboarding | `SkipBranch` | B — yalnız bulut | — |
| Onboarding | `Complete` | B — yalnız bulut | — |
| OrganizationUnit | `Create` | B — yalnız bulut | OrganizationUnits.Create |
| OrganizationUnit | `Update` | B — yalnız bulut | OrganizationUnits.Edit |
| OrganizationUnit | `Delete` | B — yalnız bulut | OrganizationUnits.Delete |
| OrganizationUnit | `Move` | B — yalnız bulut | OrganizationUnits.Edit |
| OrganizationUnit | `AddUser` | B — yalnız bulut | OrganizationUnits.ManageUsers |
| OrganizationUnit | `RemoveUser` | B — yalnız bulut | OrganizationUnits.ManageUsers |
| OrganizationUnitContext | `SetCurrentOrganizationUnit` | Kutu-yerel (buluta gitmez) | — |
| OrganizationUnitContext | `ClearCurrentOrganizationUnit` | Kutu-yerel (buluta gitmez) | — |
| SessionLock | `Lock` | Kutu-yerel (buluta gitmez) | — |
| SessionLock | `Unlock` | Kutu-yerel (buluta gitmez) | — |
| TenantDomain | `Create` | B — yalnız bulut | TenantDomains.Create |
| TenantDomain | `Delete` | B — yalnız bulut | TenantDomains.Delete |
| TenantDomain | `SetPrimary` | B — yalnız bulut | TenantDomains.Create |
| TenantDomain | `Verify` | B — yalnız bulut | TenantDomains.Create |
| TenantProfile | `UpdateContact` | B — yalnız bulut | TenantProfiles.Manage |
| TenantProfile | `UpdateCompany` | B — yalnız bulut | TenantProfiles.Manage |
| TenantProfile | `UpdateBusiness` | B — yalnız bulut | TenantProfiles.Manage |
| TenantProfile | `UpdateBilling` | B — yalnız bulut | TenantProfiles.Manage |
| TenantProfile | `UpdateChannels` | B — yalnız bulut | TenantProfiles.Manage |
| TenantProfile | `AcceptTerms` | B — yalnız bulut | TenantProfiles.Manage |
| TenantProfile | `UpdateMarketingConsent` | B — yalnız bulut | TenantProfiles.Manage |
| UserPasswordAdmin | `ResetPassword` | B — yalnız bulut | Users.ResetPassword |
| UserPin | `SetInitialPin` | B↓ kimlik kanalı | — |
| UserPin | `ChangePin` | B↓ kimlik kanalı | — |
| UserPin | `ResetPin` | B↓ kimlik kanalı | — |

### Envanter

| Servis | İşlem | Sınıf | Yetki |
|---|---|---|---|
| Allergen | `UpdateManualAllergenInfo` | B↓ (katalog / tanım / yapılandırma) | Allergens.ManageManualOverride |
| GoodsReceipt | `Create` | K → replay | GoodsReceipts.Create |
| Ingredient | `Create` | B↓ (katalog / tanım / yapılandırma) | Ingredients.Create |
| Ingredient | `Update` | B↓ (katalog / tanım / yapılandırma) | Ingredients.Update |
| Ingredient | `Delete` | B↓ (katalog / tanım / yapılandırma) | Ingredients.Delete |
| Ingredient | `Activate` | B↓ (katalog / tanım / yapılandırma) | Ingredients.Activate |
| Ingredient | `Deactivate` | B↓ (katalog / tanım / yapılandırma) | Ingredients.Deactivate |
| Ingredient | `AddUnitConversion` | B↓ (katalog / tanım / yapılandırma) | Ingredients.Update |
| Ingredient | `RemoveUnitConversion` | B↓ (katalog / tanım / yapılandırma) | Ingredients.Update |
| InventorySettings | `Update` | B↓ (katalog / tanım / yapılandırma) | Settings.Manage |
| OrderSuggestion | `ConvertToPurchaseOrders` | B — yalnız bulut | PurchaseOrders.Create |
| ProductionOrder | `Create` | K → replay | ProductionOrders.Create |
| PurchaseOrder | `Create` | B — ⚠ kutuya inen kanal yok | PurchaseOrders.Create |
| PurchaseOrder | `UpdateHeader` | B — ⚠ kutuya inen kanal yok | PurchaseOrders.Update |
| PurchaseOrder | `AddLine` | B — ⚠ kutuya inen kanal yok | PurchaseOrders.Update |
| PurchaseOrder | `UpdateLine` | B — ⚠ kutuya inen kanal yok | PurchaseOrders.Update |
| PurchaseOrder | `RemoveLine` | B — ⚠ kutuya inen kanal yok | PurchaseOrders.Update |
| PurchaseOrder | `Delete` | B — ⚠ kutuya inen kanal yok | PurchaseOrders.Delete |
| PurchaseOrder | `SubmitForApproval` | B — ⚠ kutuya inen kanal yok | PurchaseOrders.SubmitForApproval |
| PurchaseOrder | `Approve` | B — ⚠ kutuya inen kanal yok | PurchaseOrders.Approve |
| PurchaseOrder | `RevertToDraft` | B — ⚠ kutuya inen kanal yok | PurchaseOrders.RevertToDraft |
| PurchaseOrder | `MarkAsSent` | B — ⚠ kutuya inen kanal yok | PurchaseOrders.MarkAsSent |
| PurchaseOrder | `Close` | B — ⚠ kutuya inen kanal yok | PurchaseOrders.Close |
| PurchaseOrder | `Cancel` | B — ⚠ kutuya inen kanal yok | PurchaseOrders.Cancel |
| StockCount | `Create` | K → replay | StockCounts.Create |
| StockCount | `Start` | K → replay | StockCounts.Start |
| StockCount | `SetLineActualQuantity` | K → replay | StockCounts.Update |
| StockCount | `Approve` | K → replay | StockCounts.Approve |
| StockCount | `Cancel` | K → replay | StockCounts.Cancel |
| StockTransaction | `Create` | K → replay | StockTransactions.Create |
| StockTransfer | `Create` | K → replay | StockTransfers.Create |
| StockTransfer | `Send` | K → replay | StockTransfers.Send |
| StockTransfer | `Receive` | K → replay | StockTransfers.Receive |
| StockTransfer | `Cancel` | K → replay | StockTransfers.Cancel |
| Supplier | `Create` | B — ⚠ kutuya inen kanal yok | Suppliers.Create |
| Supplier | `Update` | B — ⚠ kutuya inen kanal yok | Suppliers.Update |
| Supplier | `Delete` | B — ⚠ kutuya inen kanal yok | Suppliers.Delete |
| Supplier | `Activate` | B — ⚠ kutuya inen kanal yok | Suppliers.Activate |
| Supplier | `Deactivate` | B — ⚠ kutuya inen kanal yok | Suppliers.Deactivate |
| SupplierIngredient | `Create` | B — ⚠ kutuya inen kanal yok | SupplierIngredients.Create |
| SupplierIngredient | `Update` | B — ⚠ kutuya inen kanal yok | SupplierIngredients.Update |
| SupplierIngredient | `Delete` | B — ⚠ kutuya inen kanal yok | SupplierIngredients.Delete |
| SupplierReturn | `Create` | K → replay | SupplierReturns.Create |

### Ürün / katalog

| Servis | İşlem | Sınıf | Yetki |
|---|---|---|---|
| Campaigns | `Create` | B↓ (katalog / tanım / yapılandırma) | Products.Create |
| Campaigns | `Update` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| Campaigns | `Delete` | B↓ (katalog / tanım / yapılandırma) | Products.Delete |
| Campaigns | `Activate` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| Campaigns | `Deactivate` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| Department | `Create` | B↓ (katalog / tanım / yapılandırma) | Create |
| Department | `Update` | B↓ (katalog / tanım / yapılandırma) | Update |
| Department | `Delete` | B↓ (katalog / tanım / yapılandırma) | Delete |
| Department | `Activate` | B↓ (katalog / tanım / yapılandırma) | Update |
| Department | `Deactivate` | B↓ (katalog / tanım / yapılandırma) | Update |
| Menus | `Create` | B↓ (katalog / tanım / yapılandırma) | Products.Create |
| Menus | `Update` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| Menus | `Delete` | B↓ (katalog / tanım / yapılandırma) | Products.Delete |
| Menus | `Activate` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| Menus | `Deactivate` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| ModifierGroups | `Create` | B↓ (katalog / tanım / yapılandırma) | Products.Create |
| ModifierGroups | `Update` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| ModifierGroups | `Delete` | B↓ (katalog / tanım / yapılandırma) | Products.Delete |
| ModifierGroups | `SetOptionBranchSetting` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| ModifierGroups | `DeleteOptionBranchSetting` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| ModifierGroups | `Activate` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| ModifierGroups | `Deactivate` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| ProductAvailability | `Enable` | B↓ (katalog / tanım / yapılandırma) | — |
| ProductAvailability | `Disable` | B↓ (katalog / tanım / yapılandırma) | — |
| ProductAvailability | `SetOrganizationUnits` | B↓ (katalog / tanım / yapılandırma) | — |
| ProductBarcodes | `Create` | B↓ (katalog / tanım / yapılandırma) | Products.Create |
| ProductBarcodes | `Update` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| ProductBarcodes | `Delete` | B↓ (katalog / tanım / yapılandırma) | Products.Delete |
| ProductBarcodes | `Activate` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| ProductBarcodes | `Deactivate` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| ProductBarcodes | `Lookup` | Okuma: kutu + bulut | — |
| ProductCategory | `Create` | B↓ (katalog / tanım / yapılandırma) | Create |
| ProductCategory | `Update` | B↓ (katalog / tanım / yapılandırma) | Update |
| ProductCategory | `Delete` | B↓ (katalog / tanım / yapılandırma) | Delete |
| ProductCategory | `Activate` | B↓ (katalog / tanım / yapılandırma) | Update |
| ProductCategory | `Deactivate` | B↓ (katalog / tanım / yapılandırma) | Update |
| ProductSettings | `Update` | B↓ (katalog / tanım / yapılandırma) | Settings.Manage |
| ProductVariants | `Create` | B↓ (katalog / tanım / yapılandırma) | Products.Create |
| ProductVariants | `Update` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| ProductVariants | `Delete` | B↓ (katalog / tanım / yapılandırma) | Products.Delete |
| ProductVariants | `Activate` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| ProductVariants | `Deactivate` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| ProductVariants | `SetOrganizationUnits` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| ProductVariants | `SetPrice` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| ProductVariants | `DeletePrice` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| ProductVariants | `SetComponents` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| Products | `Create` | B↓ (katalog / tanım / yapılandırma) | Products.Create |
| Products | `Update` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| Products | `Delete` | B↓ (katalog / tanım / yapılandırma) | Products.Delete |
| Products | `Activate` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| Products | `Deactivate` | B↓ (katalog / tanım / yapılandırma) | Products.Update |
| Products | `SetModifierGroups` | B↓ (katalog / tanım / yapılandırma) | Products.Update |

### Reçete

| Servis | İşlem | Sınıf | Yetki |
|---|---|---|---|
| Recipe | `Create` | B↓ (katalog / tanım / yapılandırma) | Recipes.Create |
| Recipe | `Update` | B↓ (katalog / tanım / yapılandırma) | Recipes.Update |
| Recipe | `Delete` | B↓ (katalog / tanım / yapılandırma) | Recipes.Delete |
| Recipe | `Activate` | B↓ (katalog / tanım / yapılandırma) | Recipes.Activate |
| Recipe | `Deactivate` | B↓ (katalog / tanım / yapılandırma) | Recipes.Deactivate |
| Recipe | `UpdateProductCostFromRecipe` | B↓ (katalog / tanım / yapılandırma) | Recipes.UpdateProductCostFromRecipe |
| Recipe | `SetOrganizationUnits` | B↓ (katalog / tanım / yapılandırma) | Recipes.CreateForAllOrganizationUnits |
| Recipe | `CompareVersions` | Okuma: yalnız bulut | Recipes.CalculateCost |
