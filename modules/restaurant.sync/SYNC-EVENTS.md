# Yukarı kanal olayı: zarf, okuma kararı, yükselticiler

Kutu, şubede yazdığı aggregate'in son durumunu buluta **olay** olarak gönderir (`docs/decisions/0012`).
Bu belge olayın biçimini ve bulutun onu nasıl okuduğunu anlatır. Kutuda yakalama ve bulutta
tablolara yansıtma bu belgenin konusu değildir; onlar buradaki sınıfları kullanır.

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
`CashSession`, `BusinessDay`, `StockCount`, `StockTransfer`, `ProductionOrder`, `GoodsReceipt`,
`SupplierReturn`, `StockTransaction`. Ödeme siparişin içinde değil ayrı tabloda durduğu için ayrı
bir olay tipidir. Hepsinin şema sürümü 1'dir. Listeye tip eklemek mevcut tiplerin sürümünü değiştirmez.
Kayıt `SyncDomainModule`'de `SyncEventOptions` ile yapılır.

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
