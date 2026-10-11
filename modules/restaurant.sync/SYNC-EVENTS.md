# Yukarı kanal olayı: zarf, okuma kararı, yükselticiler

Kutu, şubede yazdığı aggregate'in son durumunu buluta **olay** olarak gönderir (`docs/decisions/0012`).
Bu belge olayın biçimini, kutuda nasıl yakalanıp gönderildiğini ve bulutun onu nasıl okuyup
tablolarına yansıttığını anlatır.

## Olay = zarf + gövde

- **Gövde:** aggregate'in EF satır biçimindeki durumu (`BootstrapRow`): değerler EF alan adıyla,
  owned çocuklar iç içe. Başlangıç paketinin biçimiyle aynıdır. Kutu modelindeki her alanı yazar;
  değeri `null` olan alan da yazılır. Gövdede bir alanın hiç olmaması "kutu bu alanı tanımıyor" demektir.
- **Zarf** (`SyncEventEnvelope`): `EventId`, `StreamId` (`<EventType>/<aggregate kimliği>`),
  `StreamSeq`, `EventType`, `SchemaVersion`, `OccurredAt`, `BoxId`, `TenantId`, `OrganizationUnitId`,
  `PayloadHash` boş olamaz. `ActorUserId`, `TerminalId`, `CausationId` boş olabilir. "Boş": kimlik için
  `null` ya da `Guid.Empty`; metin için `null` ya da yalnız boşluk; `StreamSeq` ve `SchemaVersion`
  için `null` ya da 0 ve altı; `OccurredAt` için `null` ya da `default`.
- **Özet** (`SyncEventPayloadHasher`): gövdenin anahtarları sıralanmış JSON'unun SHA-256'sı
  (küçük harf hex). Alan sırası özeti değiştirmez, tek bir değer değiştirir. Zarf özete girmez.
  Kutu ve bulut aynı sınıfı kullanır.

## Okuma kararı (`SyncEventReader.Read`)

Sıra ilk uyan adımda biter:

| # | Durum | Sonuç | Neden kodu |
|---|---|---|---|
| 1 | Zarfta boş olamayan alan boş | kalıcı ret | `EventEnvelopeInvalid` (karar boş alan adlarını taşır) |
| 2 | `PayloadHash` gövdeyle tutmuyor | kalıcı ret | `EventPayloadHashMismatch` |
| 3 | Olay tipi kayıtlı değil | geçici ret | `EventTypeUnknown` |
| 4 | `SchemaVersion` bulutun bildiği en yeniden büyük | geçici ret | `EventSchemaVersionTooNew` |
| 5 | `SchemaVersion` destek penceresinin altında | geçici ret | `EventSchemaVersionTooOld` |
| 6 | Gövde yükselticilerle bugünkü sürüme çevrilir; zincirde eksik halka var | geçici ret | `EventUpcasterMissing` |
| 7 | Modelde olup gövdede olmayan alan: işaret → işaretteki değer; işaret yok, alan boş olabilir → `null`; ikisi de değil → bekletilir | bekletilmeli | `EventFieldMissing` (karar alan adlarını taşır) |
| 8 | Hiçbiri | uygulanabilir | karar, varsayılan ve `null` yazılan alanların adlarını taşır |

- Gövdede `null` olarak **var** olan alana varsayılan yazılmaz: eksik alan ile `null` alan ayrı şeydir.
- Gövdede olup bugünkü modelde olmayan alan yok sayılır.
- Owned çocuk satırlar aynı kuralla okunur. Alan adları kararda `Items[1].Label` biçimindedir.
- Gövdesi hiç gelmemiş bir owned koleksiyon boş sayılmaz, eksik sayılır (olay bekletilir): aksi hâlde
  sipariş satırsız yazılırdı. Koleksiyon boş bir liste olarak gelmişse uygulanabilirdir.
- Okuma çağıranın olayını değiştirmez; karar, gövdenin doldurulmuş kopyasını taşır.
- Karar yalnız sonucu üretir. Uygulama, bekletme ve ret kaydı çağıranın işidir.
- Bir yükseltici istisna fırlatırsa `Read` istisnayı olduğu gibi geçirir; çağıran bunu geçici hata saymalıdır.

## Destek penceresi

Bulut her olay tipi için bildiği en yeni şema sürümünü ve ondan önceki iki sürümü okur
(`SyncEventOptions.SupportedVersionCount = 3`). Daha eski sürüm geçici retle bekler. Pencere kutunun
yazılım sürümüyle değil şema sürümüyle ölçülür: biçimi değiştirmeyen kutu sürümleri pencereyi doldurmaz.

## Yukarı akan aggregate'ler

`SyncEventTypes.Aggregates` listesi tek kaynaktır: `Order` (satırları ve satır seçenekleriyle), `Payment`,
`CashSession`, `CashMovement`, `BusinessDay`, `StockCount`, `StockTransfer`, `ProductionOrder`,
`GoodsReceipt`, `SupplierReturn`, `StockTransaction`. Ödeme ve kasa hareketi ayrı tabloda durduğu için
ayrı olay tipidir. Hepsinin şema sürümü 1'dir. Listeye tip eklemek mevcut tiplerin sürümünü değiştirmez.
Kayıt `SyncDomainModule`'de `SyncEventOptions` ile yapılır.

### Yeni yola geçmiş tipler

Kutu yalnız `SyncEventTypes.Live` listesindeki tipleri yakalar: `Order`, `Payment`, `CashSession`,
`CashMovement`, `BusinessDay`, `StockTransaction`. Bu tiplerin komutu yoktur: sipariş servisinin 16
işlemi, kasa servisinin 3 işlemi (açma, kapatma, hareket ekleme) ve iş günü servisinin 2 işlemi (açma,
kapatma) `[BranchOperation]` taşır, komut yazmaz. Listedeki öteki tipler (envanter belgeleri) eski
yoldan, komutla akar; bulut projektörü onları yine okuyabilir, ama kutu göndermez. Bir tip listeye girerken komut işareti de
kaldırılır, yoksa bulutta iki yol aynı kaydı yazar.

Stok hareketi yalnız eski yoldan giden bir komutun içinde yazılmamışsa yakalanır. Komut yakalayıcısı
(`SyncCommandInterceptor`) iş birimine "eski yol komutu" işareti koyar; bu iş biriminde yazılan stok
hareketi olay olmaz, çünkü bulutta komutun yeniden çalıştırılmasıyla oluşur. Yakalanan stok
hareketleri sipariş işlemlerinin yan etkileridir: satış tüketimi, satır iptalinde tüketimin geri
alınması ve firesi, satış sırasında son kullanma tarihi geçmiş partinin firesi. İşaret iş biriminin
sonuna kadar kalır; aynı iş biriminde komuttan sonra yapılan bir sipariş işleminin stok hareketi de
yakalanmaz. Kutuda bir istek tek bir işlem çalıştırdığı için bu sınır bugün bir hareketi kaçırmaz.

Sipariş satırının stok hareketi satırı `OrderLineKey` ile gösterir (`OrderLine.LineKey`); `OrderLineId`
yerel kimliktir. Tüketim planı (`OrderLineConsumptionPlan`) kutuda kalır, buluta gitmez.

Kutuda sipariş, kasa ve iş günü işlemlerinin zamanı kutunun bulutla hizalı saatinden gelir:
`[BranchOperation]` işlemlerinde de yakalayıcı `OperationTime`'ı kurar. Gün sonu raporu buluta gitmez;
bulut kendi raporunu üretir (aşağıda).

Kutunun komut yolunda yazdığı her aggregate listede olmak zorundadır: `SyncEventRegistryCoverage_Tests`
koddaki `[SyncCommand]` işaretlerini tarar ve aggregate tipini `SyncEventCommandMap` ile olay tipine
eşler. Komuttaki adı olay tipinden farklı olan tip `Renamed`'de (`StockTransactionBatch`), olay olarak
akmayan tip gerekçesiyle `Exceptions`'ta durur (`PurchaseOrder`).

## Kutuda yakalama

- `SyncEventCaptureInterceptor` (`Restaurant.Sync.BranchBox/Events`) kutunun bütün veritabanı
  bağlamlarına `SyncBranchBoxModule`'de önyapılandırmayla eklenir. Yukarı akan bir aggregate ya da
  owned çocuğu eklenince, değişince ya da soft delete ile silinince `SavingChanges`'te aggregate başına
  tek olay yazar. Kalıcı silinen kök olay üretmez (listedeki hiçbir aggregate kalıcı silinmez).
- Gövde `SavingChanges`'te üretilir: ABP denetim alanlarını, eşzamanlılık damgasını ve soft delete
  dönüşümünü bundan önce uygular. Veritabanının henüz üretmediği değer (yeni owned satırın identity
  kimliği) gövdeye tipin varsayılanı olarak yazılır; bu kimlik zaten yereldir.
- Olay senkron modülünün bağlamına (`SyncEventOutbox`) eklenir; aggregate kendi modülünün bağlamında
  kaydedilir. İkisi aynı iş biriminin transaction'ını paylaşır: iş birimi geri alınırsa olay da yoktur.
- Zarf: kullanıcı ve terminal o anki bağlamdan; merkez komutuyla yapılan işlemde `CausationId` komutun
  kimliği. `StreamSeq` outbox'tan okunur (akışın en büyük sırası + 1, tekil indeksle korunur). Kutuda
  gönderilmiş olaylar silinmeye başlanırsa sayaç ayrı bir tabloya taşınmalıdır.
- Başlangıç paketi içe aktarılırken ve bulut projeksiyonu sırasında olay yazılmaz
  (`BootstrapImportScope`, `SyncProjectionScope`).
- `BranchSeq`: olay, komutlarla ortak şube sayacından (`SyncCommandSequenceGenerator`) sıra alır.
- Aşağı kanallarda (katalog, kimlik, yapılandırma, tanım uygulayıcıları) yakalamayı kapatan bir koruma
  yoktur. Bulutun verisinin buluta olay olarak geri gitmemesi, bu kanalların yukarı akan aggregate'lerin
  hiçbirini yazmamasına dayanır. Bir aşağı kanal bu tiplerden birini yazmaya başlarsa her uygulama
  buluta olay olarak geri gider ve kutunun kendi işlemi gibi yansıtılır. Böyle bir kanal eklenmeden önce
  yakalamayı kapatan bir kapsam eklenmelidir. `BootstrapImportScope` bu iş için kullanılmaz, çünkü
  replay ve şube işletim durumunu da etkiler. Tanım kanalı testi yalnız bugünkü durumu gösterir; bu
  varsayımı korumaz.
- Merkez komutları (`BranchCommand`) aşağı kanal sayılmaz: kutuda yürütülen komutun yazdığı aggregate
  kutunun işlemidir ve olay üretir (`CausationId`).

## Gönderim

- `SyncEventDispatchService` her akışın gönderilmemiş en küçük sıralı olayını (akışın başı) gönderir.
  Aynı akışta sonraki olay, önceki kabul edilmeden gitmez; bir akış beklerken diğerleri gider.
- Geçici ret: bekleme 15 saniyeden başlar, her denemede ikiye katlanır, en çok 15 dakikadır.
- Kapanış olayı (kapanmış kasa oturumu, kapanmış iş günü; `SyncEventTypes.WaitsForBranch`) yakalanırken
  `SyncEventOutbox.WaitsForBranch` işaretini alır. Gönderici bu olayı, aynı şubede kendinden küçük şube
  sıralı gönderilmemiş bir olay varken göndermez; kalıcı reddedilmiş olay da gönderilmemiş sayılır. Beklerken
  yalnız kendi akışı durur, öteki akışlar gider. Gerekçe: bulut kapanışta o oturumun ödemelerinden ve o
  günün siparişlerinden hesap yapar (kasa farkı, gün sonu raporu). Bekleme kanal sağlığında ayrı sayılmaz.
- Kalıcı ret: akış durur, kendiliğinden yeniden denenmez; stok komutları kanalında dead-letter olarak
  sayılır (`SyncEventMetricsProvider`). Kalıcı ret yalnız bulutun cevabındaki karardır; HTTP katmanının
  her hatası (vekil ya da WAF'ın 401/403'ü, olay ucu olmayan eski bulutun 404'ü) geçici sayılır.
- Bulut adresi, kutu kimliği ve zaman aşımı komut yoluyla ortaktır (`SyncCommandOptions`). Komut yolu
  yapılandırılmamış kutu olay da göndermez.

### Komut ve olaylar arasında gönderim sırası

Bulut eski yoldaki bazı komutları yeniden çalıştırırken yeni yoldan gelen veriye bakar: sayım açık
sipariş arar ve teorik miktarı malzeme bakiyesinden alır, envanter komutları iş gününün açık olmasını
ister. Bu yüzden komut ve olaylar şube başına tek sırayla gider:

- Sayaç ortak: komutun `Seq`'i ve olayın `BranchSeq`'i aynı şube sayacından gelir. Sayaç ilk kullanımda
  iki outbox'ın en büyük değerinden başlar. Bulut komut zincirini önceki komut bağıyla denetler; olayların
  sayaçta bıraktığı boşluk zinciri bozmaz.
- Komut göndericisi, şube sırasında komuttan önce gelen ve bulutta kabul edilmemiş bir olay varsa bekler.
- Olay göndericisi, olaydan önce gelen ve kabul edilmemiş bir komut varsa olayı göndermez.
- Bekletilen ya da kalıcı reddedilen bir olay aynı şubenin arkasındaki komutlarını da bekletir. Bu durum
  kanal sağlığında ayrı sayılmaz; bekleyen ve dead-letter sayıları görünür. Başka şube etkilenmez.

## Bulutta alım ve yansıtma

`SyncEventAppService` (`POST api/sync/events`) sırası:

1. Zarf boşsa kalıcı ret; kutu kimliği (`BranchBoxRequestAuthenticator`, komut yoluyla ortak)
   doğrulanmazsa kalıcı ret (`EventBoxRejected`).
2. Aynı `EventId` uygulanmışsa yinelenen kabul; farklı özetle gelmişse kalıcı ret (`EventConflict`).
3. Okuma kararı (yukarıdaki tablo). Gövdenin (owned dahil) kiracı/şube alanı kutununkinden farklıysa
   kalıcı ret (`EventScopeMismatch`).
4. Akış sırası şube başına: uygulanmış bir sıraya farklı olay çakışmadır; beklenenden büyük sıra
   geçici rettir (`EventSequenceGap`).
5. Gelen kutusu satırı domain yazımından önce eklenir (tekil indeks eşzamanlı teslimi durdurur).
6. Projektör (`SyncEventProjector`): satır anahtarı olmayan owned satır taşıyan belge bekletilir
   (`EventLineKeyMissing`); bağlı yukarı akan kayıt bulutta yoksa geçici ret (`EventDependencyMissing`),
   başka şubenin kaydıysa kalıcı ret. Yabancı anahtarı olmayan bağ da aynı kuralla denetlenir
   (`LogicalReferences`: kasa hareketinin oturumu); aggregate bulutta başka şubenin sahipliğindeyse bekletilir
   (`EventOwnershipMismatch`). Yoksa eklenir, varsa güncellenir. Bulut kapanmış ya da iptal edilmiş
   siparişin sahipliğini kendine almışsa siparişin kendi şubesinden gelen sonraki olay bekletilmez,
   uygulanır; başka şubenin olayı bekletilir.
7. Bulutta ilk kez yazılan stok hareketinin miktarı malzeme bakiyesine ve partiye uygulanır (aşağıda).
   Kapanmış sipariş, kasa oturumu, iş günü sahipliği bırakır; `CausationId` merkez komutunu tamamlar.
8. Kullanıcı bulutta pasif ya da yoksa olay uygulanır ve işaret açılır.
9. Kapanış türetmeleri (`SyncEventClosingEffects`, bekletme işaretleri çözüldükten sonra, aynı iş biriminde):
   - Kapanmış kasa oturumu: bulut, kutunun kapanış fotoğrafındaki yedi toplamı (nakit, kart, yemek kartı,
     diğer, nakit bahşiş, kasaya giren, kasadan çıkan) kendi ödeme ve kasa hareketi kayıtlarıyla
     karşılaştırır. Fark varsa olay yine uygulanır, kutunun değerleri kalır ve `CashDifference` işareti
     açılır (`EventCashDifference`; ayrıntı farklı toplamın adını, kutunun ve bulutun değerini taşır).
     Bahşişin nakde sayılıp sayılmadığı toplamları değiştirmez; bulutun ayarı okunmaz.
   - Kapanmış iş günü: o gün için rapor yoksa bulut gün sonu raporunu kendi yansıttığı verilerden üretir
     (`DayEndReportGenerator`), günü kutuda kapatan kullanıcı adına.
   - İkisi de silinmiş kayıtları hesaba katmaz ve aynı kapanış ikinci kez gelirse ikinci işaret ya da rapor
     üretmez.

Kurallar:

- Projektör iş kuralı, fiyat, vergi, maliyet ve yetki çalıştırmaz. Domain'in yazma koruması
  projeksiyonda çalışmaz; sahiplik kuralı projektördedir.
- Sahiplik alanları bulutun otoritesidir: yalnız ilk eklemede gövdeden alınır.
- Denetim alanları kutunun değeridir (`SyncProjectionScope`: yansıtılan nesneye denetim yazıcısı
  dokunmaz). Aynı kayıtta bulutun yazdığı kayıtlar (sahiplik devri) normal denetim alır.
- Owned çocuk eşleme anahtarıyla eşlenir (`IsSyncMatchKey`, ör. `OrderLine.LineKey`); kendi kimliği
  her veritabanında yereldir. Başlangıç paketi bu seçeneği kullanmaz: kutu satır kimliğini korur.
- Bekletme ve aktör işaretleri `SyncException`'a yazılır (`Kind`); komut reddiyle aynı tablo.
- Bekletilen olay kutuya geçici ret döner; kutu aynı olayı yeniden gönderir ve akışın sonrakini
  göndermez.
- Projeksiyon sırasında `SuppressExternalEffect` işaretli yerel olay işleyicileri çalışmaz.

### Bulutta malzeme bakiyesi

Kutudan gelen stok hareketi bulutta ilk kez yazılırken `InventoryManager.ApplyBranchStockTransactionAsync`
miktarı şubenin stok kartına ve hareketin partisine uygular. Bulut tüketimi ve parti seçimini yeniden
hesaplamaz; bakiye eksiye düşse de hareket uygulanır; stok dondurma ve iş günü kontrolü yapılmaz. Birim
maliyet değişmez: yeni yoldan gelen hareketler satış ve fire hareketleridir.

- Parti kimliği iki tarafta aynı kuraldan gelir (`StockBatchId`: stok kartı, parti numarası, son kullanma
  günü). Kutunun partisiz tüketim için açtığı numarasız parti bulutta yoksa aynı kimlikle açılır.
- Stok kartı bulutta yoksa açılır: kartın kimliği tanımdan türetildiği için (`IngredientStockCardId`)
  tanım, kimliği veren tanım aranarak bulunur.
- Parti karttan önce bağlama eklenir: kartın açılışı kaydı tetikler ve hareket, partisi yokken yabancı
  anahtarla reddedilir.
- Aynı olay ikinci kez gelirse gelen kutusu onu yinelenen sayar; bakiye yalnız ilk yazımda değişir.

## Açma kapama

Yeni yolun açma kapama ayarı yoktur. Sipariş, ödeme ve satıştan doğan stok hareketi yalnız olayla akar;
hat kapanırsa bu verinin buluta başka bir yolu yoktur.

## Eski biçimli sipariş, kasa ve iş günü komutu

Bulut `Order` aggregate tipli komutu (sipariş ve ödeme işlemleri) yeniden çalıştırmaz; kalıcı retle
`ReplayOrderCommandRetired` döner. `CashSession` ve `BusinessDay` aggregate tipli komut da (kasa açma,
kapatma, hareket ekleme; gün açma, kapatma) kalıcı retle `ReplayCashCommandRetired` alır. Bunların
replay dalları, sonuç karşılaştırmasındaki alanları, komut kabulündeki sahiplik devri, satır kimliği
eşlemesi ve katalog koruması kaldırıldı; envanter belgelerinin eski yolu çalışmaya devam eder.

## Varsayılan işareti: nasıl çalışır

`HasSyncDefault(değer)` bir EF `PropertyBuilder` uzantısıdır. Değer sütuna varsayılan olarak girmez ve
migration üretmez. Normal bir annotation migration snapshot'ına yazılırdı ve snapshot üreteci enum
değerini ad alanı olmadan yazdığı için (`PaymentType.Cash`) snapshot derlenmezdi. Bu yüzden
`SyncDefaultConvention` model kurulunca değeri çalışma zamanı annotation'ına taşır; okuyucu değeri
oradan alır. Convention `OrganizationUnitFilteredDbContext.ConfigureConventions` içinde **bir kez**
kayıtlıdır; bulut, kutu ve modül test context'leri bu sınıftan türer. Bu sınıftan türemeyen yeni bir
DbContext eklenirse convention'ı orada da kaydedin; kaydedilmezse işaret snapshot'a sızar.

## Tarifler

### Eksik gelirse varsayılan alacak bir alan tanımlamak

1. Alanın EF tanımına `HasSyncDefault(değer)` ekleyin (`using Restaurant.Shared.EntityFrameworkCore;`):

   ```csharp
   b.Property(x => x.Amount).HasPrecision(18, 4).HasSyncDefault(0m).IsRequired();
   ```

2. Değer, eski kutu bu alanı hiç göndermediğinde doğru olan değerdir. Emin değilseniz işaret koymayın:
   boş olamayan alan bu durumda bekletilir ve yanlış veri üretmez.
3. Şema anlık görüntüsü `syncDefault=` satırı için kırılır. Aşağıdaki "şema testi kırılınca" adımlarını izleyin.
4. Yükseltici yazmayın: yeni alan için yükseltici gerekmez. Bu yalnız skaler alan içindir; yeni bir owned
   navigasyon işaret alamaz ve eski kutudan hiç gelmez, olay bekletilir. Onun için aşağıdaki tarifle
   sürümü artırıp boş navigasyonu (`Owned[ad] = []`) ekleyen bir yükseltici yazın.

### Yükseltici yazmak (alanın adı, tipi ya da anlamı değişti; owned navigasyon eklendi)

1. Olay tipinin şema sürümünü artırın: `SyncDomainModule.ConfigureServices`'te `SyncEventTypes.Aggregates`
   döngüsünden **sonra** `options.AddEventType(tip, aggregate, N+1)` ile tipi yeniden kaydedin; aynı ad
   önceki kaydın üzerine yazar. `SyncEventSchemaSnapshot_Tests` her tipin sürümünü 1 bekler
   (`CurrentVersion.ShouldBe(1)`); bu doğrulamayı o tip için N+1 olacak biçimde güncelleyin.
2. `ISyncEventUpcaster` uygulayan bir sınıf yazın: `EventType`, `FromVersion = N` ve `Upcast(BootstrapRow)`.
   `Upcast` gövdenin kopyasını alır; adı değişen alan için yeni adla değeri yazıp eskisini silin.
3. Yükseltici sınıfını `SyncEventOptions.AddUpcaster` ile kaydedin.
4. Yeni sürümün altın örneğini ekleyin (aşağıdaki tarif). Eski sürümlerin örnekleri silinmez; pencerenin
   altına düşen sürümün örneği ise artık gerekmez.
5. `SyncEventSchemaSnapshot_Tests.The_registered_chain_should_have_no_missing_link` zincirde eksik halka
   olup olmadığını söyler. Eksik halka canlıda açılışı durdurmaz; yalnız o halkadan geçmesi gereken
   olaylar geçici reddedilir ve log'a olay tipi ile sürüm yazılır.

### Eşitlik testine senaryo eklemek

`Restaurant.Sync.Tests/Events/Equality/SyncEventEquality_Tests.cs`: kutuda aggregate'i
`OnBoxAsync` içinde oluşturun ve değiştirin (nesne kiracı bağlamı açıkken oluşturulmalı; ABP kiracıyı
kurucuda alır), akışı `ProjectStreamAsync` ile bulut veritabanına yansıtın, `DifferencesAsync` boş
olmalı. Bağlı aggregate'in akışı önce yansıtılır (ör. sipariş, sonra ödeme). Karşılaştırma dışı
alanlar yalnız `AggregateComparer.IsExcluded`'da durur.

### Owned satıra satır anahtarı eklemek

Satırın kimliği veritabanında üretiliyorsa bulut satırı eşleyemez ve belge bekletilir. Satıra bir
`Guid` alan ekleyin, oluşturulurken üretin, EF yapılandırmasında `.IsRequired().IsSyncMatchKey()` ve
(sahip, anahtar) tekil indeksi tanımlayın; migration'da mevcut satırları `NEWID()` ile doldurun
(`REST351_EventPipeline` örneği). Şema anlık görüntüsü ve altın örnek yenilenir.

### Şema testi kırılınca anlık görüntüyü ve altın örneği yenilemek

1. `SyncEventSchemaSnapshot_Tests` hangi alanın eklendiğini, silindiğini ya da değiştiğini adıyla söyler ve
   bugünkü şekli `Events/SyncEventSchema.received.txt` dosyasına yazar.
2. Fark kasıtlıysa dosyayı inceleyin, içeriğini `Events/SyncEventSchema.snapshot.txt` üzerine yazın (ilk
   satırdaki `#` açıklamasını koruyun) ve `*.received.txt` dosyasını silin.
3. Dosyayı yenilemek yalnız eklenen alan boş olabiliyorsa ya da işaretliyse yeter. Boş olamayan ve
   işaretsiz bir alan eklendiyse, güncellenmemiş kutuların o tipteki bütün olayları bekletilir: ya
   `HasSyncDefault` koyun ya da bunu bilerek kabul edin. Yeni bir **owned navigasyon** eklendiyse, ya da
   alanın **adı veya tipi** değiştiyse dosyayı yenilemek yetmez: yükseltici yazın ve yeni sürümün altın
   örneğini ekleyin.
4. Altın örnek yoksa `SyncEventGoldenSamples_Tests` kırılır ve adayı `Events/Golden/<Tip>.v<N>.received.json`
   olarak yazar. Adayı inceleyin, `.received` uzantısını silerek kabul edin. Aday EF metadata'sından
   üretilir: her alan için varsayılan olmayan bir değer, her owned koleksiyonda bir çocuk.
   Gerçek bir kutudan alınmış gövde varsa onu tercih edin.
