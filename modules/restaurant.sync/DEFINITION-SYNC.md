# Reçete ve tanım senkron kanalı (REST-327)

Aktif BranchBox'ın satış ve stok tüketimi için gereken hammadde/reçete tanımlarını, mal kabul
için gereken tedarikçileri ve gönderilmiş satınalma siparişlerini (REST-344) yeniden bootstrap
olmadan güncel tutar.

## Kapsam ve sahiplik

| Bölüm | İçerik | Şube daraltması |
| --- | --- | --- |
| `Ingredients` | `IngredientDefinition`, temel birim, dönüşümler, alerjen ve besin değerleri | Kiracı geneli |
| `Recipes` | `Recipe`, owned kalem/alt reçete/OU bağları ve bütün `RecipeVersion` geçmişi | Tenant-wide veya kutunun şubesinde uygulanabilir |
| `Suppliers` | `Supplier` ve `SupplierIngredient` (fiyat); silinmişler `IsDeleted` ile | Kiracı geneli |
| `PurchaseOrders` | Gönderilmiş (`Sent`) `PurchaseOrder` ve owned satırları; satır kimlikleri korunur | Yalnız kutunun şubesi |

Bölüm adları bootstrap kayıt defterindekilerle aynıdır, kapsamları farklıdır
(`DefinitionChannelSections`): paket yalnız belgelerin gösterdiği tedarikçileri ve geçmiş
penceresindeki siparişleri taşır.

**Sipariş yalnız eklenir.** Gönderimden sonra siparişin yazarı şubedir: mal kabul teslim
miktarını yazar, tam teslimde sipariş kapanır, kapatma ve iptal şube komutu olarak kutuda
çalışır (`INVENTORY-AUTHORITY.md`). Kutu bu bölümde mevcut siparişe dokunmaz
(`RowImportMode.InsertOnly`), aynadan çıkan siparişi de silmez. Bulutta hâlâ açık görünen ama
kutuda kapanmış sipariş, kapanış replay'i gelene kadar içerikte kalır ve kutuda kapalı kalır.

Kanal özellikle `Ingredient`, stok bakiyesi, lot, mali hareket veya `StockTransaction`
taşımaz. Bunların yazarı şubedir. Ürün/modifier ilişkileri katalog aggregate'larına aittir ve
REST-325'te snapshot'a eklenmiştir; kalıcı katalog değişiklik akışı REST-328'in
sorumluluğudur. Aynı tabloya ikinci bir definition yazarı kurulmaz.

## Protokol

Kutu `POST /api/sync/definitions` çağrısında kendi `BoxId`, credential, protokol sürümü,
uygulanmış hash ve parça numarasını gönderir. Bulut kutu kaydından tenant/OU kapsamını çözer;
istemcinin gönderdiği kapsamı güvenilir saymaz.

İçerik başlangıç paketinin EF-metadata tabanlı satır biçimini kullanır. Bu sayede private
setter'lar, audit/soft-delete alanları ve owned ilişkiler için ayrı bir serileştirici oluşmaz.
Snapshot SHA-256 ile kimliklendirilir ve en fazla 512 KiB parçalara ayrılır:

- Bütün parçalar alınmadan canlı tabloya yazılmaz.
- Devam parçası ilk parçanın hash'ini `ExpectedHash` olarak taşır.
- Kaynak hash'i parçalar arasında değişirse bulut `ResetRequired` döner; kutu watermark
  ilerletmez ve sonraki tur sıfırdan başlar.
- İçerik hash'i istemcide yeniden hesaplanır; uyuşmazlıkta uygulama yapılmaz.
- `KnownHash` buluttaki hash ile aynıysa gövde taşınmaz ve yalnız son başarı zamanı ilerler.

Kanal delta yerine tam ayna kullanır. Bu veri aileleri tam ve sınırlı büyüklüktedir;
`RecipeVersion` geçmişi de bilinçli olarak tam tutulur. Böylece her başarılı snapshot sıra
boşluğu, kaçırılmış silme ve uzun çevrimdışılık için kendiliğinden full-resync'tir.

## Protokol aralığı ve eski kutu toleransı

Bulut kutunun protokol sürümünü eşitlikle değil, `[MinSupported, Current]` aralığıyla kontrol eder
(`SyncProtocolOptions`, kanal adı `Definition`; varsayılan 1/1). Aralıktaki kutu **kendi sürümüyle**
yanıtlanır; böylece kutunun kendi eşitlik kontrolleri değişmeden geçer. Aralığın dışındaki kutuya
`Accepted=false` döner ve yanıt bulutun `Current` sürümünü taşır. Kutu bulutun sürümünü kendi
sürümünden büyük görürse `Sync:Protocol:BoxOutdated` hata kodunu kanal raporuna yazar
(`DownstreamChannelStatus`); yerel veri ve `AppliedHash` değişmez. Küçük görürse bulut eskidir ve
kutu yalnız sürüm uyuşmazlığı kaydeder.

Kutu, bulutun yeni sürümde eklediği veriyi şöyle karşılar:

- **Bilinmeyen kayıt türü:** CLR tipi kutuda hiç bulunmayan tür atlanır (`RowSectionImporter` toleranslı
  modu). Atlanan satır sayısı kanal raporunda `SkippedRecordCount` olur. Bölümün kayıt sayısı
  doğrulaması atlananları sayar: `uygulanan + atlanan = bölüm kayıt sayısı`. Kutunun bildiği türde
  uygulanamayan bir satır bu toplamı düşürür ve tur hata verir. Başlangıç paketi bu toleransı
  kullanmaz; bilinmeyen tür orada bölümü reddeder.
- **Bilinmeyen alan:** satırdaki ya da JSON'daki tanımadığı alan yok sayılır.
- **Tanımsız enum değeri:** kayıt değer olduğu gibi yazılır ve `UnknownEnumRecordCount` ile sayılır.
  `[Flags]` enum'da tanımlı bitlerin birleşimi tanımlıdır; kutunun bilmediği bit tanımsızdır. Kayıt
  atlanmaz: atlanan bir kayıt ona bağlı kayıtların uygulanamamasına ve turun düşmesine yol açardı.
  O değeri işleyen kod yalnız o kayıtta hata verebilir.

Sayılar kutuda bellekte, kutu başladığından beri birikimli tutulur ve her heartbeat'te gider; kutu
yeniden başlarsa sıfırlanır. Kutunun yazılım sürümü değişince kanalın ilk turu `KnownHash` olmadan
gider ve bulut tam veriyi gönderir; sürüm tam eşitleme bittikten sonra `DefinitionSyncState`'e
yazılır.

## Atomiklik ve silme

`Ingredients`, `Recipes`, `Suppliers`, `PurchaseOrders` bu sırayla aynı Unit of Work içinde
uygulanır (tedarikçi fiyatı hammadde tanımına, sipariş tedarikçiye yabancı anahtarla bağlı);
`DefinitionSyncState` watermark'ı aynı committe ilerler. Eksik/zorunlu bölüm, satır sayısı veya
hash hatasında watermark değişmez. Tam aynadan çıkan hammadde ve reçete kökleri fiziksel
silinmez, soft-delete edilir; tarihsel `RecipeVersion` kayıtları korunur.

Satınalma bölümleri kutuda zorunlu değildir: eski bulut sürümü onları göndermez ve kutu yalnız
hammadde/reçete aynasını uygular. Eski kutu ise yeni bölümleri yok sayar. Bu yüzden protokol
sürümü değişmedi; dağıtım sırası önce bulut, sonra kutulardır.

## Açık sipariş kararlılığı

Reçeteyi mutfağa gönderme/teslim anında yeniden çözmek, açık adisyondaki bir satırın stok
sonucunu merkezdeki daha sonraki bir reçete değişikliğine bağlardı. Bu nedenle
`OrderLineAddedEto`, `Inventory.CaptureFrozenConsumptionPlans=true` iken Inventory-owned
`OrderLineConsumptionPlan` üretir:

- kullanılan kök/alt reçete kimlikleri ve sürüm numaraları,
- modifier deltaları uygulanmış nihai ingredient miktarları

satır eklenirken dondurulur. Fire/teslim tüketimi
`Inventory.UseFrozenConsumptionPlans=true` iken yalnız bu plana bakar; plan yoksa güncel
reçeteye sessizce düşmek yerine açık iş hatası verir. İki bayrak da varsayılan kapalıdır.
Güvenli rollout: önce plan üretimini aç, yeni satırların planlandığını doğrula, bu tarihten
önceki açık satırlar kalmayınca kullanım bayrağını aç. Böylece modüller arası doğrudan
Order→Recipe bağımlılığı veya riskli bir cross-module backfill oluşmaz.

**Replay'de plan yeniden çözülmez** (spec 0003, ADR 0010). Kutu satır eklerken dondurduğu planı
komuta eklenti olarak yazar; bulut aynı planı kendi satır kimliğiyle kaydeder ve tüketimi ondan
yapar. Böylece kesinti sırasında yayınlanan bir reçete sürümü kutunun satışını etkilemez (BR-7) ve
iki tarafın düştüğü miktar eşit kalır. İki bayrak açıkken replay koruması (`ReplayCatalogGuard`)
satıştan sonraki reçete/hammadde tanımı değişikliği yüzünden komutu reddetmez; bayraklar
kapalıyken reçete değişikliğinde ve hammadde tanımının `ConsumptionChangedAt` alanı satıştan sonra
ilerlediyse (birim dönüşümü eklendi, silindi, katsayısı değişti) reddeder. Alan tanım kanalıyla
kutuya da iner.

## Gözlemlenebilirlik ve geri alma

`DefinitionSyncState`, uygulanan hash/sürüm, son deneme/başarı, son hata ve ardışık hata
sayısını şube başına tutar. `/api/branchbox/status`, `DefinitionHash`, `DefinitionVersion`,
`DefinitionLastSuccessAt` ve `IsDefinitionStale` alanlarını yayınlar. Bayatlık uyarıdır;
çevrimdışı satışı durdurmaz.

`Sync.DefinitionSyncEnabled` kiracı setting'i varsayılan kapalıdır ve bulutta değerlendirilir.
Geri almak kanalı kapatır; kutu son tutarlı aynayla çalışır. Tüketim planı geçişi ayrıca
`Inventory.CaptureFrozenConsumptionPlans` ve `Inventory.UseFrozenConsumptionPlans` ile geri
alınabilir.
