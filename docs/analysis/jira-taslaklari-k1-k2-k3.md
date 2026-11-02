# Jira taslakları — K1, K2, K3

> Kaynak: `docs/analysis/kutu-bulut-islem-matrisi.md`. Üç karar 2026-10-04'te Talip tarafından
> onaylandı ve aynı gün Jira'ya yazıldı: Taslak 1 → REST-341, Taslak 2 → REST-344,
> Taslak 3 → REST-345. Kanonik metin artık Jira'dadır; bu dosya tarihsel kayıttır.

| Taslak | İşlem | Tür | Üst kayıt |
|---|---|---|---|
| 1 — K1 | **REST-341'in açıklaması ve başlığı yeniden yazılır** | Bug (mevcut) | REST-312 (değişmez) |
| 2 — K2 | Yeni kayıt | Story | REST-313 (E3) |
| 3 — K3 | Yeni kayıt | Bug | REST-313 (E3) |

Bağlantılar: Taslak 3 **blocks** Taslak 1 (REST-341'in kabul kriterleri yeni şubede ilk stok
kartını içeriyor; kimlik ayrışması çözülmeden kriter 3 güvenilir biçimde geçemez).
Taslak 2 **relates to** REST-329.

---

## Taslak 1 — REST-341 (yeniden yazım)

**Başlık:** [E2] Kutuda "mutfağa gönder" 500 veriyor: varyantın stok bağlantısı kutuya inmiyor,
replay satışı stok yüzünden reddediyor

**Etiketler:** branchbox, bug, inventory, offline-sync (değişmez)

### Açıklama

#### Belirti (2026-10-03, VM testi, REST-339)

Şube kutusunda bir siparişte "Mutfağa gönder" (`POST /api/order/orders/{id}/lines/fire`) **500**
döndü. Sipariş kombo bir ürün içeriyordu: "Çıldıran Cheeseburger Menü" (Composite). Bileşenleri
"Triple Cheeseburger" (Recipe) ve "Pepsi 330 ml" (DirectStockLink).

```
System.InvalidOperationException: Nullable object must have a value.
   at Restaurant.Inventory.Services.ProductConsumptionResolver.ResolveVariantAsync(...) ProductConsumptionResolver.cs:line 113
   at ...ProductConsumptionResolver.ResolveVariantAsync(...) line 132   (Composite → bileşen)
   at ...OrderLineStockConsumptionService.CalculateRequirementsAsync(...) line 137
   at ...OrderLineStockConsumptionService.ConsumeAsync(...) line 66
   at Restaurant.Order.Services.OrderAppService.FireLinesAsync(...) line 220
```

#### Kök neden

* Kutunun katalog snapshot'ı varyantın stok bağlantısını taşımıyor. `CatalogProductVariantDto`
  yalnız `StockMode` içeriyor; `StockIngredientDefinitionId`, `StockQuantity` ve `StockUnitCode`
  kutuya inmiyor. Kutudaki Pepsi kaydında bu alanlar boş, bulutta dolu.
* `ProductConsumptionResolver`, `DirectStockLink` dalında `!.Value` ile alanların dolu olduğunu
  varsayıp çöküyor.

#### İlişkili risk: replay satışı stok yüzünden reddediyor

* Şubenin stok kartı yoksa ilk tüketimde stok 0 ile oluşturuluyor
  (`InventoryManager.GetOrCreateIngredientAsync`).
* Ardından `OrderLineStockConsumptionService.EnsureStockAvailableAsync` çalışıyor.
  `AllowNegativeStock` varsayılanı `false` ve replay için istisna yok; `Inventory:BulkInsufficientStock`
  fırlatılıyor.
* Sonuç: kutuda fiziksel olarak gerçekleşmiş satış bulutta **kalıcı olarak reddediliyor**. Bu,
  stok sayımı yapılmamış her yeni şubede her siparişte yaşanır.

#### İlişkili risk: replay reçeteyi bulutun güncel hâliyle çözüyor

* `OrderLineAddedEventHandler` satır eklenince tüketim planını dondurur (REST-327). Replay'de
  plan kutudan taşınmıyor; bulut onu replay anındaki geçerli reçeteyle yeniden çözüyor.
* Kesinti sırasında reçete değişirse kutu eski sürümle, bulut yeni sürümle düşer. Tüketim
  karşılaştırılmadığı için ret oluşmaz; sapma sessizdir.

#### Karar (2026-10-04, kutu/bulut işlem matrisi K1 — 2026-10-03 kararının 1. maddesinin yerine geçer)

1. **Stok tüketimi iki tarafta da oluşur.** Satış kutuda bir şube olgusudur (K); tüketim onun
   türetilmiş etkisidir ve kutu ile bulut kendi stoğunu bir kez düşer (`ReplayBehavior.Preserve`
   değişmez). Gerekçe: REST-329 gereği sayım, mal kabul ve stok ekranları kutuda çalışıyor ve
   kutudaki bakiyeyi okuyor. Tüketim yalnız bulutta olsaydı kutudaki bakiye satışları hiç
   görmezdi; sayımda teorik stok yanlış okunur, replay'de ise bu alan karşılaştırılmadığı için
   ayrışma sessiz kalırdı.
2. **Karar kutuda verilir, replay itiraz etmez.** Kutuda `AllowNegativeStock` kutusuz şubedeki
   gibi uygulanır. Replay'de (`ReplayContext.Operation != null`) yeterlilik kontrolü hiçbir zaman
   engellemez; bakiye eksiye düşer, eksi bakiye stok ekranında ve raporda işaretlenir.
3. **Tüketim planı kutunun reçete sürümüyle sabitlenir.** Kutunun dondurduğu reçete bağları
   (`RecipeId + VersionNumber`) komutla buluta taşınır; bulut aynı sürümleri kullanır. Siparişin
   `catalogVersion` damgasının reçete karşılığıdır.

Vazgeçilen: tüketimi yalnız bulutta çalıştırmak (2026-10-03 kararı). Tutarlı olması için sayım ve
mal kabulün kutudan çıkması, yani REST-329'un geri alınması gerekirdi.

#### Yapılacaklar

* `CatalogProductVariantDto` ve `CatalogSnapshotApplier`: `StockIngredientDefinitionId`,
  `StockQuantity`, `StockUnitCode` alanlarını taşı. Change-feed yolunu da kapsa.
* `OrderLineStockConsumptionService.EnsureStockAvailableAsync`: replay bağlamında atla; eksiye
  düşen kalemleri logla ve işaretle. Aynı kuralı replay edilen diğer stok tüketen akışlarda
  (üretim, zayi, iptal) kontrol et.
* Tüketim planının reçete bağlarını kutudan buluta taşı. Bulutta replay'de `OrderLineAddedEventHandler`
  planı bu bağlarla çözmeli, güncel reçeteyle değil. Kutuya inen tanım kanalının reçete
  sürüm geçmişini (`RecipeVersion`) taşıdığını doğrula.
* `ProductConsumptionResolver`: eksik stok bağlantısında (`DirectStockLink` ama malzeme ya da
  miktar yok) `null.Value` yerine hata kodu ve varyant kimliği taşıyan `BusinessException` fırlat.
  Bulutta bozuk ürün kaydı da 500 üretmemeli.

#### Kabul kriterleri

1. Kutuda kombo, reçeteli ve doğrudan stok bağlantılı ürünlerle "mutfağa gönder" başarılı olur ve
   **kutuda** stok hareketi oluşur.
2. Aynı komut buluta replay edilince bulutta stok **bir kez** düşer; iki tarafın tüketim
   miktarları eşittir.
3. Stok kartı olmayan ya da stoğu 0 olan yeni bir şubede, kutuda kabul edilmiş satış replay'de de
   kabul edilir; bulutta stok eksiye düşer ve eksi bakiye görünür. Dead-letter oluşmaz.
4. Kutuda satıştan sonra reçetenin yeni sürümü yayınlanıp replay ondan sonra gerçekleşirse bulut,
   kutunun kullandığı reçete sürümüyle düşer.
5. Bulutta doğrudan sipariş akışı (kutusuz şube) bugünkü gibi stok düşer ve
   `AllowNegativeStock=false` iken yetersiz stokta reddeder.
6. Stok bağlantısı eksik bir varyant 500 değil, anlaşılır hata kodu üretir.

#### İlgili

* REST-339 (kutu kurulum paketi VM testi), REST-340 (kasa kuralı), REST-327 (tüketim planı),
  REST-329 (envanter yazma otoritesi)
* Taslak 3 (stok kartı kimliği) bu kaydı **bloklar**
* Analiz: `docs/analysis/kutu-bulut-islem-matrisi.md` (K1)

---

## Taslak 2 — K2 (yeni Story)

**Başlık:** [E3] Satınalma siparişini ve tedarikçiyi kutuya indir; gönderilmiş siparişte teslim
alma otoritesini şubeye ver

**Etiketler:** branchbox, inventory, offline-sync

### Açıklama

#### Sorun

REST-329 ile mal kabul kutuda çalışıyor. Mal kabul bir satınalma siparişine bağlı ve siparişin
satırına yazıyor (`GoodsReceiptAppService.CreateAsync` → `purchaseOrder.RegisterGoodsReceiptLine`,
`CloseIfFullyReceived`). Ancak `PurchaseOrder`, `Supplier` ve `SupplierIngredient` kutuya **yalnız
bootstrap paketiyle** iniyor; sonrasında hiçbir kanal onları taşımıyor.

Sonuçları:

1. Kutu aktive olduktan sonra bulutta gönderilen sipariş kutuda yok. **Şube o sipariş için mal
   kabul yapamaz.**
2. Bootstrap sonrası eklenen tedarikçi kutuda yok.
3. Sipariş iki yazarlı: bulut satırları, onayı, gönderimi, kapatmayı ve iptali yazıyor; kutu
   teslim alınan miktarı ve tam teslimde kapanışı yazıyor. Örneğin bulut, kutunun henüz
   replay edilmemiş bir mal kabulünü görmeden siparişi iptal edebilir. `Cancel` teslim alınmış
   mal varken reddetmek üzere yazılmış, ama bulut o malı henüz bilmiyor.

#### Karar (2026-10-04, kutu/bulut işlem matrisi K2)

* `PurchaseOrder`, `Supplier`, `SupplierIngredient` bulut otoritesinde kalır ve tanım kanalıyla
  (REST-327) kutuya iner (B↓). Kapsam: kutunun şubesine ait siparişler; tedarikçiler kiracı
  geneli.
* Siparişin yazma otoritesi **duruma göre** bölünür:
  * `Draft` → `PendingApproval` → `Approved` → `Sent` geçişleri ve satır düzenlemesi: **bulut**.
  * `Sent` sonrası (teslim alma, tam teslimde kapanış, elle kapatma, iptal): **şube**. Bulut
    portalından yapılan elle kapatma ve iptal, aktif kutulu şubede `BranchCommand` olarak kutuya
    gider (REST-329 kanalı). Böylece "iptal edilmiş siparişe mal kabul" yarışı tek yazarda
    çözülür.
* Kutuya inen sipariş, `Sent` sonrasında kanaldan gelen sürümle **ezilmez**: aşağı kanal yalnız
  bulutun yazdığı alanları taşır ya da `Sent` sonrası siparişleri yalnız ilk kez iner.

Vazgeçilen: mal kabulü siparişten bağımsızlaştırmak (siparişsiz mal kabul, eşleştirme bulutta).
Mevcut mal kabul akışını ve fiyat sapması kontrolünü bozardı.

#### Yapılacaklar

* Tanım kanalına satınalma bölümü ekle: `PurchaseOrder` + `PurchaseOrderLine`, `Supplier`,
  `SupplierIngredient`. Snapshot özetine dâhil et (`DEFINITION-SYNC.md` güncellenir).
* `PurchaseOrderLine.Id` `int` identity'dir ve `GoodsReceiptLine` buna bağlıdır. Kutuya inerken
  satır kimlikleri **korunmalıdır** (bootstrap'taki `BootstrapIdentityInsert` yolu). SQL Server'da
  doğrula; SQLite test host'u bunu kanıtlamaz.
* Bulutta aktif kutulu şubenin `Sent` sonrası siparişine doğrudan yazmayı engelle; elle kapatma ve
  iptali `BranchCommand`'a yönlendir. `InventoryBranchCommandRegistry`'ye `ClosePurchaseOrder` ve
  `CancelPurchaseOrder` ekle; kutuda bu iki işlem `[SyncCommand]` taşır.
* Kutu tarafında aşağı kanalın `Sent` sonrası alanları ezmediğini test et.
* `INVENTORY-AUTHORITY.md` ve `KUTU-REHBERI.md` §8 güncellenir; karar `docs/decisions/` altına ADR
  olarak yazılır.

#### Kabul kriterleri

1. Kutu aktive olduktan sonra bulutta oluşturulup gönderilen sipariş, tanım kanalının bir sonraki
   turunda kutuda görünür ve kutuda mal kabul edilebilir.
2. Kutuya inen siparişin satır kimlikleri buluttakiyle aynıdır; kutudaki mal kabul buluta replay
   edilince aynı satırlara yazılır.
3. Bootstrap sonrası eklenen tedarikçi ve tedarikçi-hammadde fiyatı kutuda görünür.
4. Aktif kutulu şubede bulut portalından gönderilmiş siparişi kapatmak veya iptal etmek bulut
   veritabanına doğrudan yazmaz; komut kutuda çalışır ve replay ile buluta döner.
5. Kutuda kısmi mal kabul yapılmış ama henüz replay edilmemiş bir sipariş için bulutta verilen iptal
   komutu kutuda reddedilir (teslim alınmış mal var) ve ret buluta bildirilir.
6. Aşağı kanal, `Sent` sonrası siparişin kutuda yazılmış teslim miktarlarını ezmez.

#### İlgili

* REST-329 (envanter yazma otoritesi), REST-327 (tanım kanalı), REST-319 (bootstrap kapsamı)
* Analiz: `docs/analysis/kutu-bulut-islem-matrisi.md` (K2)

---

## Taslak 3 — K3 (yeni Bug)

**Başlık:** [E3] Bootstrap sonrası oluşan şube stok kartı kutuda ve bulutta farklı kimlik alıyor;
replay kalıcı olarak reddediyor

**Etiketler:** branchbox, bug, inventory, offline-sync

### Açıklama

> **Durum: kod okumasıyla bulundu, yeniden üretilmedi.** İlk iş, aşağıdaki senaryoyu bir replay
> entegrasyon testiyle göstermektir. Test hatayı göstermezse kayıt kapatılır.

#### Beklenen hata

Şube stok kartı (`Ingredient`) her veritabanında `(IngredientDefinitionId, OrganizationUnitId)`
için tekildir, ama kimliği ilk hareket anında `InventoryManager.GetOrCreateIngredientAsync` içinde
`GuidGenerator.Create()` ile **rastgele** üretilir. Bu kod kutuda ve bulut replay'inde ayrı ayrı
çalışır. Bootstrap ile gelen kartların kimliği iki tarafta aynıdır; bootstrap sonrasında **ilk kez
oluşan** her kart iki tarafta farklı kimlik alır.

Kartı kimliğiyle taşıyan komutlar:

| Komut | Beklenen sonuç |
|---|---|
| `CreateStockTransaction` | Sonuç listesindeki `ingredientId`, `SyncReplayRegistry.ValidateResult` tarafından karşılaştırılıyor → `ReplayResultMismatch` → dead-letter |
| `CreateStockCount` (kısmi sayım, `IngredientIds`) | Kapsam kutunun kart kimlikleriyle geliyor, bulutta yok |
| `SetStockCountLine(id, ingredientId)` | Bulutta `_ingredientRepository.GetAsync(ingredientId)` kaydı bulamıyor |

Kuyruk sırası korunduğu için kuyruğun başındaki ret geçilmez; dead-letter 15 dakikada bir yeniden
denenir ve her seferinde yeniden reddedilir. **Şubenin bütün senkronu durur.**

#### Senaryo

1. Merkez yeni bir hammadde tanımlar: "Jalapeño". Tanım kanalıyla kutuya iner.
2. Şube ilk kez mal kabul yapar. Kutu kartı `A` kimliğiyle oluşturur; replay'de bulut kartı `B`
   kimliğiyle oluşturur.
3. Şube kutudan 0,5 kg zayi girer (`CreateStockTransaction`). Kutunun sonucunda `ingredientId = A`,
   bulutun sonucunda `B` → ret.

#### Karar (2026-10-04, kutu/bulut işlem matrisi K3)

Kart kimliği **deterministik** olarak türetilir: `(TenantId, IngredientDefinitionId,
OrganizationUnitId)` üçlüsünden ad tabanlı UUID (v5 mantığı). İki taraf aynı kimliği
kendiliğinden üretir; yeni kanal, eşleme tablosu ya da payload değişikliği gerekmez. Mevcut
kartlara dokunulmaz.

Vazgeçilenler: kartı yalnız bulutta oluşturup kutuya indirmek (kutu internetsizken yeni hammaddeyle
hareket yapamazdı); komutları tanım kimliğiyle taşıyıp `ingredientId`'yi karşılaştırmadan çıkarmak
(üç komutun sözleşmesini değiştirir, ayrışma raporlarda yaşamaya devam ederdi).

#### Yapılacaklar

1. **Yeniden üretim:** senaryoyu replay entegrasyon testi olarak yaz (kutu ve bulut tarafı ayrı
   kart oluşturur, ardından `CreateStockTransaction` replay'i). Test kırmızı olmadan düzeltmeye
   geçilmez.
2. `GetOrCreateIngredientAsync`: yeni kart kimliğini deterministik üret. Üretim tek bir yardımcıda
   olsun; kutu ve bulut aynı kodu kullanır.
3. Soft delete: tekil indeks yalnız `IsDeleted = 0` satırlarında geçerli. Aynı üçlü için silinmiş
   bir kart varsa yeni kart **eklenmez**, silinmiş kart canlandırılır; yoksa birincil anahtar
   çakışır.
4. Sahada bootstrap sonrasında iki tarafta farklı kimlikle oluşmuş kart var mı, kontrol sorgusu
   yaz ve rollout öncesi çalıştır. Varsa düzeltme (kimlik eşitleme) ayrı bir göç adımıdır.

#### Kabul kriterleri

1. Yeniden üretim testi düzeltmeden önce kırmızı, sonra yeşildir.
2. Bootstrap sonrası ilk kez kullanılan bir hammadde için kutu ve bulut aynı kart kimliğini üretir.
3. `CreateStockTransaction`, kısmi `CreateStockCount` ve `SetStockCountLine` bu kart üzerinden
   replay'de kabul edilir.
4. Silinmiş bir kartın tanımı yeniden kullanıldığında kart canlanır, çakışma oluşmaz.
5. Bootstrap ile gelen mevcut kartların kimliği değişmez.

#### İlgili

* REST-341 (bu kayıt onu bloklar), REST-329, REST-299 (replay sonuç karşılaştırması),
  REST-319 (bootstrap kimlik koruması)
* Analiz: `docs/analysis/kutu-bulut-islem-matrisi.md` (K3)
