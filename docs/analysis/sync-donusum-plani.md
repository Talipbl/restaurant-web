# Senkron dönüşüm planı — yukarı kanal olgu alımına, aşağı kanal toleranslı okumaya

> Durum: taslak (2026-10-08). Kod değişmedi. Her faz ayrı bir spec olarak `specs/active/`'e girer
> ve ayrı plan onayı alır (AGENTS.md kural 1–2). Önceki analiz: `docs/analysis/replay-olgu-alimi-analizi.md`.

## 0. Karar ve açık alt kararlar

**Karar (kullanıcı, 2026-10-08):**

- **Yukarı kanal:** Kutu iş işlemiyle aynı transaction içinde outbox'a **olgu** yazar
  (transactional outbox). Bulut komutu yeniden çalıştırmaz, olguyu kendi tablolarına yansıtır.
- **Olay yükseltme (upcasting):** Bulut, eski sürümlü kutudan gelen olayı kendi bildiği son
  sürüme çevirir. Eksik alan varsayılan değer alır.
- **Aşağı kanal:** Mevcut snapshot polling ve delta senkronu kalır. Eski sürümdeki kutu yeni
  JSON'u okurken hata vermez: bildiği alanları alır, bilmediklerini atar (tolerant reader).

Alt kararlar A1–A5 ve olay biçimi 2026-10-08'de onaylandı ve **ADR 0012**'ye yazıldı
(`docs/decisions/0012-senkron-olgu-outbox-toleransli-okuma.md`). Olay, aggregate'in EF satır
biçimindeki durumudur (`BootstrapRow`); ayrı sözleşme DTO'ları yazılmaz.

| # | Soru | Karar | Gerekçe |
|---|---|---|---|
| A1 | Upcasting'de **hangi** eksik alan varsayılan alır? | Varsayılan entity'nin model creation'ında, şemaya dokunmayan bir işaretle tanımlanır (`HasSyncDefault`). Projektör EF metadata'sından okur. İşaretsiz ve nullable olmayan alan eksikse olay **o aggregate'in akışında** bekletilir ve mutabakat kaydı açılır. | `unitPrice` eksik geldiğinde 0 atamak, sessizce bedava satış kaydeder. EF `HasDefaultValue` reddedildi: CLR varsayılanına eşit değeri INSERT'e koymaz ve her varsayılan bir migration ekler. |
| A2 | Olayın biçimi ne olsun? | Sipariş, kasa, iş günü ve belge tipli envanter işlemleri (sayım, transfer, üretim, mal kabul, iade) için **aggregate durum anlık görüntüsü**. Stok hareketleri için **tekil olay**. | Aggregate başına tek sözleşme olur, projektör basit bir upsert'e iner. Stok hareketi doğası gereği eklemeli bir defter olduğu için tekil olay ona uyar. |
| A3 | Kutu bilmediği alanı attıysa, güncellendikten sonra o veriyi nasıl alır? | Kutu sürümü değişince her aşağı kanal **bir kez tam eşitleme** yapar. | Toleranslı okuma veri kaybını sessiz yapar: watermark ilerler, alan hiç gelmez. Tam eşitleme bu boşluğu kapatır. Katalog ve kimlik kanalında `ResetRequired`, tanım ve yapılandırma kanalında tam snapshot zaten var. |
| A4 | Sipariş satırı kimliği nasıl taşınır? | `OrderLine`'a kutuda üretilen bir `LineKey` (Guid) eklenir. `int Id` her veritabanında yerel kalır. Projektör satırı `LineKey` ile eşleştirir. | `OrderLine.Id` tablo genelinde artan bir identity. Kutunun ürettiği değer buluttakiyle çakışır; bugünkü `LineIdMap` bu yüzden var. Id'yi Guid'e çevirmek API'yi, ön yüzü ve mutfak ekranını etkiler. Ek bir anahtar bunların hiçbirini etkilemez. |
| A5 | Kutu, bulutun bilmediği **yeni** bir olay sürümü gönderirse ne olur? | **Geçici ret.** Kutu bekler, bulut güncellenince olay akar. Kural: önce bulut güncellenir, sonra kutular. | Bulut "aşağı" yükseltme (downcast) yapamaz. Kalıcı ret, bugünkü kuyruk tıkanmasını geri getirir. |

## 1. Mevcut yapı: plana göre durum

### 1.1 Yukarı kanal

| Parça | Bugün | Plandaki yeri |
|---|---|---|
| Outbox yazımı | `SyncCommandRecorder` iş işlemiyle aynı UoW'de yazıyor (`autoSave: false`). Transactional outbox zaten var. | **Korunur.** Değişen şey yük: komut + argüman yerine olay zarfı + aggregate durumu. |
| Yakalama noktası | `SyncCommandInterceptor`, `[SyncCommand]` olan AppService metodunda çalışıyor (36 metot). | **Değişir.** EF `SaveChanges` sırasında değişen aggregate yakalanır. Yakalama metoda bağlı olmaz; yeni bir metot olay üretmeyi unutamaz. |
| Gönderici | `SyncCommandDispatchService`: şube genelinde en küçük `Seq`, kalıcı retle kuyruk durur. | **Değişir.** Gönderim aggregate akışı bazında yapılır. Bekletilen bir akış diğerlerini durdurmaz. |
| Bulut alımı | `SyncCommandAppService` + `SyncReplayRegistry` + `ReplayCatalogGuard` + `ValidateResult`. | **Kaldırılır.** Yerine olay alımı + yükseltme + projektör gelir. |
| Domain'deki replay dalları | ~50 yerde `ReplayContext` (kimlik, numara, zaman, ek, eksi stok kararı). | **Kaldırılır.** Bulut domain'i bu aggregate'ler için çalıştırmaz. |
| Sahiplik bırakma | Replay'de `ReleaseOwnershipAsync` (`CloseOrder`, `CancelOrder`, `CloseCashSession`, `CloseBusinessDay`). | **Taşınır.** Projektör kapanmış ya da iptal edilmiş durumu yansıtırken sahipliği bırakır. |
| Merkez komutu tamamlama | `CausationCommandId` ile replay başarısına bağlı. | **Taşınır.** Olay zarfındaki `CausationId` ile projeksiyon başarısına bağlanır. |
| Kutu komut kanalı (K→B) | `BranchCommand` çekme + yürütme. | **Kalır.** Merkezin şube verisine dokunma yolu budur. |

### 1.2 Aşağı kanal: toleranslı okuma açıkları

Satır ve DTO düzeyinde okuma **zaten toleranslı**:

- `BootstrapRowSerializer.ApplyValues` kutunun kendi EF metadata'sını gezer ve yalnız bildiği
  alanları yazar. Bilinmeyen alan atılır, eksik alan yerel değeri korur.
- Kanal istemcileri `ReadFromJsonAsync` kullanıyor; System.Text.Json bilinmeyen özellikleri
  varsayılan olarak atlar.

Ama satır düzeyinin üstünde, eski kutuyu yeni buluta karşı **durduran** yedi nokta var:

| # | Nokta | Bugünkü davranış | Etki |
|---|---|---|---|
| G1 | Protokol sürümü (bulut tarafı) | `DefinitionSyncAppService:58`, `ConfigurationSyncAppService:83`, `BranchCommandAppService:161` farklı sürümü **eşitlikle** reddediyor. | Bulut protokolü yükselttiğinde, güncellenmemiş bütün kutuların kanalı durur. |
| G2 | Protokol sürümü (kutu tarafı) | `BootstrapImportService:128` paket sürümünü eşitlikle reddediyor. | Eski kutu yeni buluttan başlangıç paketi alamaz. |
| G3 | Şema sürümü | `BootstrapImportService:173` migration sürümü **eşit** olmadıkça içe aktarmayı reddediyor. | Bulutta her migration, eski kutunun yeniden kurulumunu ve tam eşitlemesini engeller. |
| G4 | Bilinmeyen entity tipi | `RowSectionImporter.ResolveAllowedType` bilinmeyen ya da sınıflanmamış tipte `BootstrapSectionNotClassified` atıyor. | Buluta yeni bir entity eklenip tanım bölümüne konunca eski kutunun tanım kanalı durur. |
| G5 | Kayıt sayısı | `DefinitionSnapshotApplier:103` uygulanan satır sayısını paketteki sayıyla eşitlikle karşılaştırıyor. | G4 tolere edilip bilinmeyen satırlar atlanırsa bu kontrol aynı kanalı bu kez burada durdurur. |
| G6 | Yapılandırma özeti | `ConfigurationSnapshotHasher` özete `"v" + ProtocolVersion` ve sabit bir alan kümesi katıyor. Kutu özeti kendi sabitiyle yeniden hesaplıyor. | Protokol sürümü değişince ya da özete yeni bir alan girince eski kutuda özet hiç tutmaz, watermark ilerlemez, kanal her turda aynı hatayı verir. |
| G7 | Değişiklik akışı türleri | `SyncChangeFeedProjectionKinds` kapalı bir liste; yorumu eski kutunun yeni türü **reddetmesi** gerektiğini söylüyor. | Bugünkü tasarım niyeti tolerant reader kararıyla çelişiyor. Kutu tarafında bu reddin nerede uygulandığı **doğrulanmadı**; ilk spec'in ilk işi bu. |

Ek risk: **yeni enum üyesi.** Eski kutu yeni bir enum değerini sayı olarak saklar. Bu değeri
`switch` ile işleyen kod istisna atabilir ya da yanlış dala düşebilir. F1'de, aşağı inen
entity'lerdeki enum'ların listesi çıkarılıp bilinmeyen değer davranışı tanımlanacak.

## 2. Hedef yapı

```
KUTU                                                    BULUT
AppService → domain → SaveChanges ─┐
                                   │ aynı transaction
              SyncEventCapture ────┤ (EF interceptor)
              (değişen aggregate → durum anlık görüntüsü / stok olayı)
                                   ▼
              SyncEventOutbox (akış = aggregate, StreamSeq)
                                   │
              Gönderici: akış bazında, bekletilen akış diğerlerini durdurmaz
                                   │  HTTPS, kutu kimliği
                                   ▼
                                SyncEventIngest ── zarf + kimlik + bütünlük ── ret (yalnız bunlar)
                                   │
                                Upcaster zinciri (vN → güncel; varsayılan yalnız işaretli alana)
                                   │
                                Akış gelen kutusu (idempotent, StreamSeq sırası)
                                   │
                                Projektör (aggregate başına; EF metadata ile durum uygular)
                                   │  sahiplik bırakma, merkez komutu tamamlama
                                   ▼
                                Bulut tabloları ──► arka plan mutabakat kontrolleri → işaret/rapor

AŞAĞI (değişmez): snapshot polling + delta; okuma toleranslı (G1–G7 kapatılır);
kutu sürümü değişince her kanal bir kez tam eşitleme yapar (A3).
```

Değişmeyenler: tek şema ve tek migration seti, `BranchCommand` (K→B), aşağı kanalların taşıma
biçimi, kutunun tek yazar olması.

## 3. Fazlar

Her faz ayrı bir spec ve ayrı bir teslimdir. Sıra bağımlılığa göredir. F1 ve F2 birbirinden
bağımsızdır, paralel yürüyebilir.

### F0 — Hazırlık (küçük)

1. **ADR 0012** yazıldı (2026-10-08). ADR 0010'un durumu "Superseded by ADR-0012" oldu.
2. **REST-344** (satınalma siparişi aşağı kanalı) mevcut hâliyle kapanır. Çalışma ağacındaki
   değişiklikler bu plana bağlanmaz.
3. **Geçiş dönemi yaması** (dönüşüm aylar sürecek, saha bu arada çalışıyor):
   - Replay'de beklenmeyen istisna ve "desteklenmeyen komut" kalıcı değil geçici ret olur
     (`SyncCommandAppService.SubmitAsync` catch blokları).
   - Maliyet işinin katalog korumasını tetiklemesi (analiz §4) testle yeniden üretilir ve
     REST-346'ya eklenir.

   **Öneri:** Yalnız bu ikisini yapın. Replay'e daha fazla emek, kalıcı olmayan koda gider.

### F1 — Aşağı kanal toleranslı okuma

Kapsam: G1–G7, enum davranışı, A3.

- Protokol sürümü eşitlik yerine **aralık** olur: bulut `[MinSupported, Current]` aralığını kabul
  eder (G1). Kutu kendi bildiğinden yeni paketi, yalnız taşıma biçimi değişmediyse kabul eder (G2).
- Başlangıç paketinin şema kontrolü (G3) için **öneri:** eşitlik kalsın, ama hata mesajı "kutuyu
  güncelleyin" desin. Başlangıç paketi tam kopyadır ve kutu kurulumu her zaman güncel sürümle
  yapılır; burada tolerans, eksik şemayla yarım kurulum riskini getirir.
- Bilinmeyen entity tipi (G4) atlanır, sayılır ve kanal sağlığına "atlandı" olarak raporlanır
  (REST-330 kanal sağlığı). Kayıt sayısı kontrolü (G5) "uygulanan + bilinçli atlanan" ile
  karşılaştırılır.
- Yapılandırma özeti (G6) yalnız kutunun bildiği alan kümesi üzerinden karşılaştırılır. Bulut
  özetin hangi alanlardan ve hangi sürümle üretildiğini yanıtta gönderir. Alternatif: bulut,
  kutunun bildirdiği protokol sürümüne göre özet üretir. **Öneri:** ikinci yol; kutuda özet
  mantığı değişmez.
- Değişiklik akışı (G7): bilinmeyen tür atlanır, sayılır, raporlanır.
- Kutu sürümü değişince her kanal bir kez tam eşitleme yapar (A3). Tetik: kutunun yerelde sakladığı
  "son eşitlenen kutu sürümü" çalışan sürümden farklıysa.

Bitti ölçütü: eski sözleşmeyle derlenmiş bir kutu istemcisinin yeni buluta karşı beş kanalı da
hatasız tamamladığını gösteren bir test. Test, bilinmeyen alan, bilinmeyen entity tipi, bilinmeyen
tür ve yeni enum değeri içeren bir paketle çalışır.

### F2 — Olay zarfı, varsayılan işareti ve yükseltme altyapısı

Olay gövdesi EF satır biçimidir (ADR 0012); ayrı sözleşme DTO projesi yazılmaz.

- **İlk iş — deneme:** `HasSyncDefault` işaretinin EF model snapshot'ına girip boş migration
  üretip üretmediği bir deneme ile kontrol edilir. Üretiyorsa işaret model kurulduktan sonra bir
  convention ile eklenir; tanım yine model creation'da kalır.
- **Zarf:** `EventId`, `StreamId` (aggregate tipi + kimliği), `StreamSeq`, `EventType`,
  `SchemaVersion`, `OccurredAt`, `BoxId`, `TenantId`, `OrganizationUnitId`, `ActorUserId`,
  `TerminalId`, `CausationId`, `PayloadHash`.
- **Varsayılan işareti** (A1): `HasSyncDefault(değer)` model creation uzantısı. Projektörün eksik
  alan kuralı: işaretli → değer, nullable → `null`, ikisi de değil → akışta beklet.
- **Upcaster kayıt defteri:** `(EventType, vN) → vN+1` satır dönüşümlerinin zinciri. Yalnız ad,
  tip ya da anlam değişikliğinde yazılır; yeni alan için upcaster gerekmez.
- **Şema anlık görüntü testi:** yukarı akan aggregate'lerin EF şekli (sütun adı, tip, nullable,
  varsayılan işareti, owned çocuklar) test klasöründe tutulur; herhangi bir değişiklik testi
  kırar ve bilinçli onay ister.
- **Altın örnekler:** her sözleşme sürümünden gerçek bir payload saklanır. Bulutun bunları bugün
  yükseltip yansıtabildiği test edilir.
- **Destek penceresi:** bulut her olay tipi için son 3 şema sürümünü kabul eder. Daha eskisi geçici
  retle bekler ve kanal sağlığında görünür. Pencere kutu yazılım sürümüyle değil şema sürümüyle
  ölçülür: biçimi değiştirmeyen kutu sürümleri pencereyi doldurmaz.

> **Not (2026-10-09):** F3 ve F4 tek işte yapıldı (REST-351 + REST-352, spec 0009). Uygulanan
> hâli `modules/restaurant.sync/SYNC-EVENTS.md` anlatır. Bu plandan farklar: akış sırası şube
> başına; satır anahtarı yalnız sipariş satırında, envanter belgeleri bulutta bekletilir (B14);
> eşitlik testi altı olay tipini kapsar; olay hattı iki bayrakla açılır, ikisi de kapalı.

### F3 — Kutu tarafı yakalama

- `SyncEventCaptureInterceptor` (EF `SaveChangesInterceptor`, yalnız kutu DbContext'lerine
  kaydedilir). Değişen yukarı kanal aggregate'ini bulur, sözleşme DTO'suna eşler ve outbox'a
  aynı `SaveChanges` içinde yazar. Desen bulutta `SyncChangeOutboxCaptureInterceptor` olarak zaten
  var.
- **Hangi aggregate yukarı akar?** Liste tek bir kayıt defterinde tutulur ve
  `docs/analysis/kutu-bulut-islem-matrisi.md`'deki K sınıfıyla eşleşir. Matristeki her K
  aggregate'inin kayıtta olduğunu bir test doğrular.
- **Satır kimliği** (A4): `OrderLine.LineKey` migration'ı. Aynı ihtiyacın başka owned çocuklarda
  da olup olmadığı (sayım satırı, transfer satırı, mal kabul satırı) bu fazda envanterlenir.
- **Gönderici:** akış bazında sıra. Bekletilen bir akış diğerlerini durdurmaz. Bağımlılıklar
  (ör. iş günü kapanışının o günün siparişlerini beklemesi) bulutta projektörde çözülür, kutuda
  gönderim sırasında değil.
- **Uçtan uca eşitlik testi:** kutu test host'unda bir senaryo çalışır, olaylar bulut test
  host'unda yansıtılır, iki veritabanındaki aggregate EF metadata'sı üzerinden alan alan
  karşılaştırılır. Elle tutulan bir alan listesi yoktur; yeni alan otomatik olarak teste girer.
  Bu test F3'ten itibaren her fazın bitti ölçütüdür.

### F4 — Bulut tarafı alım ve projeksiyon altyapısı

- `SyncEventIngest` uç noktası: yalnız zarf, kutu kimliği ve bütünlük retleri kalıcıdır
  (analizdeki R1–R3).
- Akış gelen kutusu: `EventId` ile idempotent, `StreamSeq` sırasıyla uygulanır. Boşluk varsa akış
  bekler (geçici).
- **Projektör tabanı:** durumu EF metadata'sı üzerinden uygular. `BootstrapRowSerializer`'daki
  çözümler (backing field, owned çocuğu anahtarla eşleştirme, `ConcurrencyStamp`'i atlama, denetim
  alanlarını koruma) burada yeniden kullanılır, kopyalanmaz.
- **Bulut olay işleyicilerinin sınıflanması:** her yerel olay işleyicisi "projeksiyonda çalışır"
  ya da "çalışmaz" diye işaretlenir. İşaretsiz işleyiciyi bulan bir tarama testi yazılır
  (`OrderWriteGuarded` taramasıyla aynı desen). Örnek: tüketim işleyicisi çalışmaz, çünkü tüketim
  olgu olarak geliyor. Değişiklik akışı çalışır.
- **Mutabakat:** arka plan kontrolleri (fiyat katalogdan farklı, kullanıcı pasif, kasa farkı)
  `SyncException` kaydını genişleterek işaret üretir, ret üretmez. Mutabakat ekranı FED
  kapsamındadır.

### F5 — Siparişi taşı (en büyük getiri)

Güncelleme (2026-10-10, spec 0011 / REST-353): sistem production'da olmadığı için gölge mod, pilot
şube ve şube bazında geçiş ayarı yapılmadı. Sipariş doğrudan yeni yola geçti, siparişin eski yolu silindi.

- Sipariş (satırları ve seçenekleriyle) ve ödeme son durum olarak, satıştan doğan stok hareketleri ayrı
  olay olarak yukarı akar. Tüketim planı kutuda kalır; stok hareketi satırı satır anahtarıyla gösterir.
- Bulut stok hareketinin miktarını malzeme bakiyesine ve partiye uygular, tüketimi yeniden hesaplamaz.
- Geçiş süresince kasa, iş günü ve envanter belgeleri eski yoldadır; komut ve olaylar şube başına tek
  gönderim sırasıyla gider (`modules/restaurant.sync/SYNC-EVENTS.md`).
- Bulut eski biçimli sipariş komutunu kalıcı retle karşılar.
- Bitti ölçütü: eşitlik testi yeşil, VM'de uçtan uca satış ve gün sonu kutudakiyle aynı.

### F6 — Kasa ve iş günü

F5 ile aynı desen. Güncelleme (2026-10-10, spec 0012 / REST-354): bekleme projektörde değil kutuda
yapılır. Kapanmış kasa oturumu ve kapanmış iş günü olayı, şubenin kendinden önceki bütün olayları
bulutta kabul edilmeden gönderilmez; bulut olayın şube sırasını bilmediği için bekleme kutuda daha
basittir. Beklerken yalnız kendi akışı durur, diğer akışlar durmaz. Kasa kapanış farkı bulutta yeniden
hesaplanıp reddedilmez: kutunun değeri uygulanır, toplamlar farklıysa mutabakat işareti açılır. Gün sonu
raporunu bulut kendi verisinden üretir; kutunun raporu buluta gitmez. Kasa ve iş gününün eski yolu silindi.

### F7 — Envanter

- Belge tipli işlemler (sayım, transfer, üretim, mal kabul, iade): durum anlık görüntüsü.
- Stok hareketleri (`StockTransaction`, tüketim, parti çekişleri): tekil olay, eklemeli defter.
- Bulutta maliyet yeniden hesaplama işi (`RecalculateRecipeCostsJob`) "projeksiyonda çalışır"
  sınıfındadır: maliyet bulutun kendi türetmesidir. Bu iş artık hiçbir retle ilişkili olmaz.
- PO kapatma ve iptali (REST-344 kapsamı) bu fazda olaya taşınır.

Güncelleme (2026-10-11, spec 0013 / REST-355): beş belge, satınalma siparişi ve stok hareketleri yalnız olayla
akar; kutu buluta hiç komut yazmaz, envanter komutu kalıcı ret alır. Kartın birim maliyeti kutunun değeridir:
stok hareketi kartın hareket sonrası maliyetini, parti numarasını ve son kullanma tarihini taşır; bulut
maliyeti yeniden hesaplamaz, reçete maliyetini kendisi türetir. Belge satırları satır anahtarıyla eşlenir.
Transferde şube, taraf ve durum kuralı projektördedir; transferin kutulara inmesi REST-358'e ayrıldı.
Uygulanan hâli `modules/restaurant.sync/SYNC-EVENTS.md` anlatır.

### F8 — Söküm

Bütün şubeler yeni yola geçip eski outbox'lar boşalınca silinir: `SyncReplayRegistry`,
`ReplayCatalogGuard`, `ValidateResult`, `SyncCommandInterceptor`, `[SyncCommand]` attribute'ları,
domain'deki `ReplayContext` dalları, `InventoryManager.IsReplayingBranchDecision`, `LineIdMap`.
`ReplayContext`'in kutuda kullanılan parçaları (yakalama zamanı) varsa yeni yakalamaya taşınır.

Bitti ölçütü: `ReplayContext` için yapılan arama domain ve uygulama projelerinde sonuç vermez.

Güncelleme (2026-10-14, spec 0014 / REST-356): söküm yapıldı. Kutunun komut kaydı, gönderimi ve ölçüsü;
bulutun komut ucu (`api/sync/commands`), replay kayıt defteri ve sonuç karşılaştırması; domain'deki replay
bağlamı ve komut eklenti düzeneği; `[SyncCommand]` işareti ve iki komut tablosu silindi (tek migration,
`REST356_DropSyncCommandPath`). Kutu saati yakalama ayrı bir araca taşındı (`BranchOperationTimeInterceptor`);
şube olay sırası yalnız olay outbox'ından sürer. Heartbeat'in ve kutu durum ucunun komut alanları yerinde
kalır ve sabit değer taşır; protokol sürümü değişmedi. Adlandırma kalıntıları bekleyen bulgulardadır
(`docs/analysis/sync-bekleyen-bulgular.md` B38).

## 4. Sürüm ve rollout kuralları

1. **Önce bulut, sonra kutular.** Bulut her zaman kutunun gönderdiği olay sürümünü ve kutunun
   okuduğu aşağı kanal sözleşmesini bilir.
2. **Bulut kutuya geriye doğru uyumludur:** son 3 kutu sürümü (F2 penceresi, F1 protokol aralığı).
3. **Sözleşme değişikliği türleri:** yeni opsiyonel alan → sürüm yükselmez. Yeni zorunlu alan,
   alan silme, tip ya da anlam değişikliği → sürüm yükselir ve upcaster yazılır. Alanın anlamı
   aynı adla asla değişmez.
4. **Geçişte iki yol bir arada:** kutu güncellenince eski komutlar eski yoldan boşalır, yeniler
   olay olarak gider. Söküm (F8) bütün kutuların outbox'ındaki eski komut sayısı 0 olunca yapılır;
   bu sayı kanal sağlığı raporunda görünür. Söküm yapıldı (2026-10-14, spec 0014): sistem production'da
   olmadığı için madde 5 uygulandı, eski outbox'ların boşalması beklenmedi.
5. **Production öncesi istisna (2026-10-10):** sistem production'da değilken bir tip doğrudan yeni yola
   geçebilir; kutularda bekleyen eski komut boşaltılmaz, geliştirme kutuları yeniden kurulur (F5'te
   uygulandı). Production'a çıkıldıktan sonra madde 4 geçerlidir.

## 5. Riskler

| Risk | Öneri |
|---|---|
| Projektörün bir alanı unutması bulutta sessiz veri eksikliği üretir. | Uçtan uca eşitlik testi her fazın bitti ölçütüdür. Projektör hatası yeniden yansıtılarak düzeltilir: olaylar saklanır. |
| Gölge modda iki yol aynı tabloyu yazar. | Gölge modda olay yalnız kuru çalıştırılır; gerçek yazım tek yoldan yapılır. |
| Upcaster varsayılanı yanlış anlam taşır. | A1: varsayılan yalnız sözleşmede işaretli alanlara. Varsayılanı olan alanın her yükseltmesi sayılır ve raporlanır. |
| Toleranslı okuma veri kaybını sessiz yapar. | A3 tam eşitleme + atlanan tip/alan sayısının kanal sağlığında gösterilmesi. |
| Olay saklama hacmi. | Uygulanmış ve 90 günden eski olaylar arşivlenir. Kesin süre F4 spec'inde belirlenir. |
| Kutuda ele geçirilmiş kimlikle sahte satış. | Kutu kimliği ve revoke mekanizması kalır. Arka plan mutabakatı anomaliyi işaretler. Bu risk bilinçli olarak kabul edilir (ADR 0012'de yazılır). |

## 6. Jira

Yazıldı (2026-10-08): epic **REST-347** (E7). F0a REST-348, F0b REST-346, F1–F8 REST-349 … REST-356.
Ayrıntı ve E3 taraması: `docs/analysis/jira-taslaklari-sync-donusumu.md`.

## 7. Sonraki adımlar

1. ~~A1–A5 alt kararlarının onayı~~ — onaylandı (2026-10-08).
2. ~~ADR 0012~~ — yazıldı (2026-10-08).
3. İlk spec: **F1** (bağımsız, küçük, sahada hemen işe yarar) ya da **F2** (yukarı kanalın önkoşulu).
   **Öneri:** F1. Her bulut güncellemesi bugün eski kutuları durdurma riski taşıyor (G1, G6) ve bu
   risk dönüşümün geri kalanından bağımsız.
