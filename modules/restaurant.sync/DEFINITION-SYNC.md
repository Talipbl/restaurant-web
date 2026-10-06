# Reçete ve tanım senkron kanalı (REST-327)

Aktif BranchBox'ın satış ve stok tüketimi için gereken hammadde/reçete tanımlarını yeniden
bootstrap olmadan güncel tutar.

## Kapsam ve sahiplik

| Bölüm | İçerik | Şube daraltması |
| --- | --- | --- |
| `Ingredients` | `IngredientDefinition`, temel birim, dönüşümler, alerjen ve besin değerleri | Kiracı geneli |
| `Recipes` | `Recipe`, owned kalem/alt reçete/OU bağları ve bütün `RecipeVersion` geçmişi | Tenant-wide veya kutunun şubesinde uygulanabilir |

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

## Atomiklik ve silme

`Ingredients` önce, `Recipes` sonra aynı Unit of Work içinde uygulanır; `DefinitionSyncState`
watermark'ı aynı committe ilerler. Eksik/zorunlu bölüm, satır sayısı veya hash hatasında
watermark değişmez. Tam aynadan çıkan kökler fiziksel silinmez, soft-delete edilir; tarihsel
`RecipeVersion` kayıtları korunur.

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
