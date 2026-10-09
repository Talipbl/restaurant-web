# Transactional change-feed (REST-328)

Katalog ve kimlik kanallarının timestamp taramasını payload taşımayan, kalıcı ve sıralı bir
değişiklik akışıyla değiştirir. Yapılandırma (REST-326) ve tanım/reçete (REST-327) kanalları
küçük/tam ayna oldukları için bu akışa alınmaz.

## Yazma ve dağıtım

- Bulut `WebDbContext` içindeki ilgili EF değişikliğiyle aynı transaction'a
  `SyncChangeOutbox` ekler. AppService dışındaki manager/repository yolları da bu yüzden
  kapsanır.
- Outbox yalnız tenant, kanal, projection türü/kimliği, operasyon ve zamanı taşır. Projection
  gövdesi, credential, PIN veya PIN hash'i taşımaz.
- Bulut worker'ı sinyali tenant'ın iptal edilmemiş kutularına fan-out eder. Her
  tenant + OU + kanal akışındaki `Sequence`, `SyncChangeFeedStream` satırında transaction
  içinde monoton artırılır.
- Feed sayfası en fazla 500 sinyaldir. Sinyaller projection'ı yeniden okumak için kullanılır;
  katalog aggregate'ı kökü ve gerekli bağımlılıklarıyla gönderilir.

`SaveChangesInterceptor`, EF `ExecuteUpdate`/`ExecuteDelete` ve ham SQL'i göremez. Katalog veya
kimlik tablosunda böyle bir üretim yolu eklenirse aynı transaction'a açıkça outbox sinyali
yazılmalı ya da işlem normal tracked entity yazımına çevrilmelidir.

## Kutu uygulaması

Kutu `FeedGeneration` ve `AfterSequence` gönderir. Projection uygulaması,
`SyncChangeFeedInbox` kayıtları ve kanal cursor'ı aynı Unit of Work içindedir. Aynı sayfa tekrar
gelirse cursor ve inbox üzerinden no-op olur. Sıra boşluğu, farklı nesilde delta, retention
watermark'ının gerisi veya sunucunun ilerisindeki cursor tam snapshot zorunluluğu doğurur.

Silme, projection'ın mevcut hâli veya açık tombstone ile taşınır. Açık siparişlerin geçmiş
referanslarını kırmamak için katalog uygulayıcısının soft-delete davranışı korunur.

### Eski kutu toleransı

Kutu, daha yeni buluttan gelen ve kendisinin tanımadığı veriyi şöyle karşılar:

- **Tanınmayan projection türü:** `SyncChangeFeedProjectionKinds.IsKnown` false dönen zarf turu
  durdurmaz. Kutu zarfı inbox'a yazar, imleç ilerler ve atlanan zarf sayısı kanal raporunda
  `SkippedRecordCount` olur (katalog ve kimlik kanalı ayrı sayılır). Kutu veriyi zaten snapshot
  listelerinden aldığı için türü tanımayan zarfın içeriği kutuya yazılmaz. Daha önce işlenmiş
  (inbox'ta kayıtlı) zarf yeniden sayılmaz.
- **Bilinmeyen alan:** DTO'da olmayan JSON alanı yok sayılır, kaydın bilinen alanları yazılır.
- **Tanımsız enum değeri (katalog):** kayıt değer olduğu gibi yazılır ve `UnknownEnumRecordCount`
  ile sayılır; bkz. `DEFINITION-SYNC.md`.

Kutunun yazılım sürümü değişince katalog ve kimlik kanalı ilk istekte `Since`, `FeedGeneration` ve
`AfterSequence` göndermez. Bulut imleçsiz isteği tam snapshot olarak yanıtlar (`SyncChangeFeedReader`:
nesil ya da sıra yoksa `IsFullSnapshot`). Kutu bu yanıtı, akışta güncel olsa da (aynı nesil, ilerlemeyen
`ToSequence`) "zaten uygulandı" saymaz ve uygular: önceki sürümün atladığı kayıtlar ancak böyle gelir. Sayfalı tam eşitlemede sonraki sayfalar durumdaki imleçle
sürer; sürüm son sayfada `CatalogSyncState` / `IdentitySyncState` içindeki `LastSyncedSoftwareVersion`
alanına yazılır. Tam eşitleme ortada kesilir ve süreç yeniden başlarsa sürüm hâlâ eski görünür ve
tam eşitleme baştan yapılır.

## Backfill, retention ve rollout

Data seed, mevcut tenant + kanal için deterministik kimlikli tek `ResetRequired` baseline
sinyali üretir; tekrar çalıştırmak yeni kayıt oluşturmaz. İlk cursorsuz istek zaten tam
snapshot'tır.

Saatlik retention işi yalnız:

1. son 30 günde heartbeat gönderen, iptal edilmemiş bütün kutuların onayladığı ve
2. en az 30 günlük

feed satırlarını temizler. Uzun süre çevrimdışı kalan kutu döndüğünde `MinRetainedSequence`
gerisindeyse tam snapshot alır. İşlenmiş outbox satırları da aynı 30 günlük yaş sınırından
sonra temizlenir; feed ile aralarında fiziksel FK yoktur.

`Sync.CatalogChangeFeedEnabled` ve `Sync.IdentityChangeFeedEnabled` tenant setting'leri
varsayılan kapalıdır. Güvenli sıra migration + backfill + outbox birikimi, gözlem, sonra tenant
bazında kanal bayrağını açmaktır. Geri almak bayrağı kapatır ve legacy timestamp yolunu tekrar
kullanır; kalıcı feed verisini silmez.

## Sır güvenliği

Katalog ve kimlik senkron AppService'leri auditing dışında tutulur. DTO'lardaki credential ve
PIN hash alanları ayrıca `[DisableAuditing]` taşır. Outbox/feed/inbox tablolarının hiçbirinde
PIN materyali veya serbest payload kolonu yoktur.
