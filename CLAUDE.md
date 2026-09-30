# CLAUDE.md — Restaurant.Web çalışma kuralları

Mimari kararlar **[ADR.md](ADR.md)**'de, çalıştırma bilgisi **[README.md](README.md)**'de.
Burası yalnızca *çalışma tarzı*. Üçünü birbirine kopyalama.

## Dil

Kullanıcıya verilen her cevap **Türkçe** — ilk mesajdan itibaren, araç anlatımları ve
özetler dâhil. Kod ve commit mesajları koddaki konvansiyonu izler (yeni yorumlar Türkçe).

## Commit ve git

- **Otomatik commit atma.** Story/bugfix bitince dur ve raporla. Yalnızca açıkça
  "commit at" denince commit at; izin o commit'e özeldir.
- **`git stash` kullanma.** Baseline karşılaştırması için sırasıyla: (1) stack trace
  dokunduğun dosyalara değiyor mu bak, (2) `git diff` / `git log -p`, (3) gerekiyorsa
  **`git worktree add` ile ayrı klasörde** kontrol et. Stash, commit edilmemiş saatlerce
  çalışmayı sessizce kaldırır.
- Riskli her komuttan önce `git status`.
- Branch adı = Jira anahtarı (`REST-266`, `FED-160`). Ana dal `master`.

## Doğrulama

| İstek | Doğrulama |
| --- | --- |
| **Geliştirme / yeni davranış** | Test sınıfı yaz; pratik değilse başarılı build + kod incelemesi. Tarayıcı açma. |
| **Bug fix** | Canlı test — hatayı fiilen üret ve düzeldiğini doğrula. |

Belirsizse tarayıcıya gitme, sor.

```bash
dotnet build Restaurant.Web.slnx
```

`*.Tests` projeleri Debug'da solution build'e **dahil değil**; testi doğrudan hedefle:

```bash
dotnet test modules/restaurant.shared/Restaurant.Shared.Tests/Restaurant.Shared.Tests.csproj
```

MSBuild özelliği geçen komutları (`dotnet publish … /p:Version=…`) **PowerShell'de** çalıştır:
Git Bash (MSYS) `/p:` argümanını Windows yoluna çevirir ve komut "yalnızca bir proje
belirtilebilir" (MSB1008) ile düşer. Bash'te kalmak gerekiyorsa `-p:Version=…` biçimini kullan.

Şema + seed: `dotnet run --project apps/Restaurant.Web -- --migrate-database`
Yeni migration: `dotnet ef migrations add <Ad> --project persistence/Restaurant.Persistence --startup-project apps/Restaurant.Web`

## Bağlam maliyeti

- **Uzun komut çıktısını filtrele.** `dotnet build`/`test` çıktısını `grep` ile hata ve
  özet satırlarına indir; tam çıktı bağlamda kalıcı yer kaplar.
- **Dosya düzenlemek için `Edit`/`Write` kullan**, `sed`/`python` ile yeniden yazma —
  harness değişen dosyanın tamamını bağlama geri basıyor.
- Jira issue'larını yalnız gereken alanlarla çek.

## Kodlama konvansiyonları

- **İş kuralı `*Manager` domain servisinde**, AppService ince kalır. Testlerin ağırlığı
  `*.Tests/DomainServices` altında.
- **Modül adı tekil, namespace gerekirse çoğul.** Klasör `restaurant.<tekil>`, proje
  `Restaurant.<Tekil>.<Katman>`. Namespace ancak modülün kök adı bir entity adıyla
  çakışıyorsa çoğullaşır (`Restaurant.Devices`, çünkü `Device` entity'si var); aksi hâlde
  tekil kalır (`Restaurant.Order`). Ayrıntı ADR'de.
- **HTTP controller elle yazılır.** ABP auto-routing kapalı; AppService yazmak endpoint
  üretmez. `*.HttpApi/Controllers` altına ekle ve Swagger'da gördüğünü doğrula.
  **Controller'ın assembly'si MVC uygulama parçası olmak zorunda:** modülün
  `PreConfigureServices`'inde `PreConfigure<IMvcBuilder>(b => b.AddApplicationPartIfNotExists(...))`
  yoksa yol sessizce **404** döner — kutuda beyaz listenin verdiği 404'ten ayırt edilemez.
  Host projesine (ör. `apps/Restaurant.BranchBox`) controller eklerken de gerekir.
- **Shared'ın controller'ı iki projeye ayrılır.** Şube kutusunda görünmesi gereken uç nokta
  `Restaurant.Shared.BranchBox.HttpApi`'ye; kiracı/host yönetimi `Restaurant.Shared.HttpApi`'de
  kalır. İlkine eklemek o uç noktayı **şube LAN'ına açmak** demektir — bilinçli karar olsun.
- **Mapping'de boilerplate yok.** Bire bir eşlemeler için tanım yazma, Mapster
  convention'ına güven; yalnız hesaplanmış/farklı isimli alanları tek bir `IRegister`'da
  tanımla. Kaynağı olmayan alana `Ignore` yazma. Çağrı yerlerinde daima
  `ObjectMapper.Map<TSource,TDestination>(...)` — `.Adapt<>()` **kullanma** (farklı
  `TypeAdapterConfig`'e bakar, hesaplanmış alanları sessizce boş bırakır). Mapster
  runtime'da derlendiği için başarılı build eşlemeyi kanıtlamaz; fiilen çalıştır.
- **Ayar mı entity mi:** davranış değiştiren, kiracı bazında açılıp kapanan → ABP
  **Setting**; kiracıya ait olgusal veri → **entity**. Referans: onboarding (REST-266).
- **Davranış değiştiren yenilik varsayılan kapalı** gelir; önce backfill, sonra flag.
- **Lokalizasyon:** kullanıcıya görünen her metin `tr/en/ru` üçlüsüne eşzamanlı eklenir;
  hata kodları `*ErrorCodes` sabitlerinden gelir.
- **Framework'ü yeniden yazma.** ABP'de hazır çözüm var mı diye önce bak (bilinmeyen host
  404'ü, host-only izin engeli, antiforgery — hepsi mevcut).

## Sık çarpılan tuzaklar

Koddan okunamayan, tekrar tekrar zaman kaybettiren davranışlar:

- **ABP ayar satırını siler:** varsayılana eşit değer yazınca satır silinir. "Yazıldı mı"
  sinyali gerekiyorsa `forceToSet` şart.
- **ABP ayarları üzerine DELTA kanalı kurulamaz; `ISettingManager.DeleteAsync` sandığın şeyi
  yapmaz.** Ayar varsayılana döndürülünce satır silindiği için "silindi" sinyali üretecek kayıt
  geride kalmaz; `Setting`/`FeatureValue` ayrıca güvenilir bir değişiklik damgası taşımaz. Doğru
  model tam snapshot + içerik özeti üzerinden **ayna** (bkz. REST-326, `CONFIGURATION-SYNC.md`).
  Uygularken iki tuzak daha: (1) satırları repository ile yazmak veritabanını doğru ama davranışı
  ESKİ bırakır — ABP ayarları dağıtık önbellekten okur, yazma `ISettingManager`/`IFeatureManager`
  üzerinden yapılmalı; (2) tek bir ayarı silmenin yolu `SetAsync(name, null, ...)`'dır —
  `DeleteAsync(providerName, providerKey)` adına rağmen **sağlayıcının tamamını** siler ve kapsam
  dışı ayarları da götürür.
- **`[ExposeServices]` somut tipi kaydetmez.** `IncludeSelf = true` yazılmadıkça sınıfın kendisi
  konteynere girmez; birden çok arayüz verildiğinde ABP **ilkini** implementasyona bağlar,
  kalanları ona yönlendirir (yani singleton örnek paylaşılır). Testte somut tipi çözmeye
  çalışmak `ComponentNotRegisteredException` verir — arayüz üzerinden çöz.
  **Tersi de doğru:** `[ExposeServices]` YAZMAMAK özel arayüzü kaydetmez — ABP'nin convention'ı
  `I{SınıfAdı}` desenine bakar, `XExporter : IBootstrapSectionExporter` uymaz. Belirti sessizdir:
  somut tip çözülür ama `IEnumerable<IArayüz>` **boş gelir**, istisna ve log olmaz. Bir arayüz
  üzerinden çoklu kayıt (exporter/plugin/handler) yazıyorsan
  `[ExposeServices(typeof(IArayüz), IncludeSelf = true)]` şart.
- **`[ReplaceDbContext]` yalnızca ARAYÜZÜ yönlendirir, somut tipi değil.** `EfCoreRepository<XDbContext, …>`
  somut context'i kullandığı için `WebDbContext`'e düşmez; üretimde bağlantı dizesi aynı olduğu
  için fark edilmez, ama SQLite kullanan test host'unda o repository gerçek SQL Server'a bağlanmaya
  çalışır. Yeni bir modül EF context'i eklerken `BranchBoxTestsModule`'deki `Configure<XDbContext>`
  listesine de eklemek gerekir.
- **`FindAsync` change tracker'a bakar, `FirstOrDefaultAsync` bakmaz.** Aynı iş biriminde
  eklenmiş ama henüz kaydedilmemiş satır LINQ sorgusunda görünmez; upsert döngülerinde bu
  mükerrer kayıt üretir. Doğal anahtarla arıyorsan önce `set.Local.FirstOrDefault(...)`,
  sonra veritabanı.
- **`ISoftDelete` `Volo.Abp` namespace'inde**, `Volo.Abp.Data`'da veya
  `Volo.Abp.Domain.Entities`'te değil (ABP 10). `IDataFilter` gerçekten `Volo.Abp.Data`'da
  olduğu için `using Volo.Abp.Data;` yeterli sanılıyor ve `Disable<ISoftDelete>()` "tip
  bulunamadı" veriyor. Bir tipin namespace'ini tahmin etmek yerine, aday tam adları tek bir
  probe dosyasında `typeof(...)` ile derleyip elemek en hızlı yol.
- **Arayüze üye eklemek başka modülün test double'ını sessizce kırar.** `*.Tests` Debug'da
  solution build'e dâhil olmadığı için `IOrderAppService`'e bir metot eklemek yeşil build
  verir, ama `Restaurant.Shared.Tests/Fakes/FakeOrderAppService` gibi cross-module double'lar
  derlenmez hâle gelir ve bu ancak o test projesi ÇALIŞTIRILINCA görünür. AppService
  arayüzüne üye eklediysen `grep -rl "I<Modül>AppService" --include=Fake*.cs` ile double'ları
  tara.
- **PEM'den yüklenen sertifika Kestrel'de sunucu sertifikası olarak çalışmaz.**
  `X509Certificate2.CreateFromPemFile(...)` özel anahtarı **ephemeral** bir depoda bırakır;
  Windows'ta Schannel bunu TLS sunucu sertifikası olarak kabul etmez ve el sıkışma "sertifika
  yok" gibi sessizce başarısız olur — sertifikanın kendisi geçerli olduğu için hata yanıltıcıdır.
  Çözüm: `LoadPkcs12(cert.Export(X509ContentType.Pfx), null, MachineKeySet | PersistKeySet)` ile
  export/import. Aynı tuzak testte sunucu tarafı sertifika kurarken de çıkar. **İkinci yüzü
  (REST-331 Faz 4): ECDSA anahtarında `MachineKeySet` yönetici olmayan hesapta "Erişim engellendi"
  verir** — CNG makine deposu (`ProgramData\Microsoft\Crypto\Keys`) LocalService'e kapalı; RSA başka
  depoya düştüğü için RSA'lı testler yeşil kalır. Önemli olan kalıcılıktır, makine deposu değil:
  erişim reddinde `UserKeySet | PersistKeySet`'e düş (bkz. `BranchBoxCertificateProvider.LoadFromPem`).
  Yeni bir sunucu sertifikası yolunu loopback `SslStream` el sıkışmasıyla sına.
- **`CertificateRequest.LoadSigningRequest*` varsayılanda CSR uzantılarını YÜKLEMEZ.** İmza
  doğrulanır ama `CertificateExtensions` sessizce boş gelir; SAN'a bakan her denetim geçerli CSR'ı
  "ad tutmuyor" diye reddeder. Uzantıları yalnız okuyorsan
  `CertificateRequestLoadOptions.UnsafeLoadCertificateExtensions` ver ("Unsafe" kopyalama
  senaryosu içindir). Aynı ailede: `X509Certificate2.CreateFromPemFile(yol)` tek parametreyle
  anahtarı da aynı dosyada arar ve atar — yalnız sertifika okuyacaksan `ImportFromPem` kullan.
- **EF, nullable kolonlu unique index'e sessizce `IS NOT NULL` filtresi ekler.** `HasIndex(x => new { x.A, x.NullableB })`.`IsUnique()` yazınca üretilen migration `filter: "[NullableB] IS NOT NULL"` içerir; yani **B'nin null olduğu satırlar benzersizlik korumasının dışında kalır** ve istediğin tekillik garantisi tam da en çok güvendiğin yerde yoktur. Build ve testler bunu göstermez, ancak migration'ı okuyunca fark edilir. SQL Server unique index'te NULL'ları birbirine eşit sayar; `.HasFilter(null)` ile filtreyi kaldırmak doğru davranışı verir. Nullable ayrımlı unique index yazdıysan **migration'daki `filter:` satırını gözle doğrula**.
- **Owned tip `[Owned]` yazılmadan tek bir DbContext'te patlar.** EF Core'un convention keşfi bir
  tipi non-deterministik biçimde "owned olmayan" sayabiliyor; `OwnsMany` o zaman *"already
  configured as non-owned"* ile düşer. Sinsi yanı: aynı model bir context'te (ör. `WebDbContext`)
  sorunsuz kurulup migration bile üretirken, başka bir context'te (ör. `SyncDbContext`) patlar —
  yani **build ve migration yeşil, hata yalnızca o context'i kuran testler çalışınca çıkar**.
  Yeni bir owned koleksiyon eklerken tipe `[Owned]` yaz (bkz. `OrderLine`,
  `BranchBootstrapPackageSection`). Öznitelik ayrıca **"bu tip köküyle taşınır" bilgisinin tek
  okunabilir kaynağı**: replikasyon/bootstrap kodu "owned mı" sorusunu EF modeli olmadan yanıtlamak
  zorunda kalıyor ve öznitelik yoksa tipi bağımsız sanıyor (`ModifierIngredientDelta` böyle çıktı).
- **Owned çocuğun anahtarını, onu izlemeye ALMADAN önce doldur.** `OwnsMany` koleksiyonuna eklenen
  nesne eklendiği anda anahtarıyla izleyiciye girer; anahtar `ValueGeneratedNever` ise (ör.
  `OrderLineModifierSelection.Position`) o an hepsi varsayılan değerdedir ve ikinci çocuk
  *"another instance with the same key value is already being tracked"* ile düşer. Değerleri EF
  entry'si üzerinden sonradan yazmak geç kalır — anahtarı CLR nesnesine (backing field'a) önce yaz,
  sonra koleksiyona ekle. **İkinci yüzü:** mevcut bir owned çocuğu aynı anahtarlı YENİ bir örnekle
  değiştirmek de aynı istisnayı verir; "koleksiyonu bütün olarak yenile" deseni ancak anahtarlar her
  seferinde yeniden üretiliyorsa çalışır. Anahtar korunuyorsa (kopya/replikasyon) çocukları anahtarla
  eşleştir: eşleşeni yerinde güncelle, olmayanı ekle, artığı sil (bkz. `BootstrapRowSerializer`).
- **Entity'yi System.Text.Json ile taşımak `private set` alanları SESSİZCE düşürür.** STJ tek
  public ctor'u parametre adlarıyla eşleyip çağırır; ctor'da olmayan ve setter'ı private/protected
  olan her alan (sayaç, denetim alanları, `IsDeleted`, `ConcurrencyStamp`) varsayılan değerle
  gelir — istisna yok. REST-319'da `OrderSequence.LastNumber` 3 gidip 0 geldi: kutu sipariş
  numarasını baştan üretip buluttakilerle çakışacaktı; testler yakalamadı çünkü sayaçlar hep 0'dı.
  Entity kopyalıyorsan EF metadata'sı üzerinden oku/yaz (`entry.Property(..).CurrentValue`,
  backing field'a erişir — bkz. `BootstrapRowSerializer`). Round-trip testini **varsayılan olmayan,
  private setter'lı** bir değerle yaz.
- **Mevcut satıra dışarıdan gelen `ConcurrencyStamp` yazmak UPDATE'i sıfır satıra düşürür.** ABP
  kaydederken belirtecin *güncel* değerini "beklenen orijinal" olarak kullanır (istemcinin gönderdiği
  damga deseni). Kopyalanan satırın damgası yereldekiyle tutmadığı için `AbpDbConcurrencyException`
  gelir — aynı paketin ikinci uygulaması ya da herhangi bir replikasyon güncellemesi patlar.
  Kopya/replikasyon yazımında mevcut satır güncellenirken `property.IsConcurrencyToken` olan
  sütunları atla (eklemede kopyalamak doğru).
- **EF identity'yi kaldıran migration'ı SESSİZCE üretir, patlaması deploy'da olur.** Bir `int`
  identity anahtarı kaldırınca (ör. owned tipi value object'e çevirip anahtarı değiştirmek) EF
  `RenameColumn` + `AlterColumn(...).OldAnnotation("SqlServer:Identity", ...)` üretir; `migrations add`
  ve build yeşildir. SQL Server identity'yi `ALTER` ile kaldıramadığı için hata ancak betik
  üretilirken / veritabanına uygulanırken gelir: *"To change the IDENTITY property of a column, the
  column needs to be dropped and recreated"*. Üstelik yeniden adlandırılan sütun eski identity
  değerlerini taşır. Identity'ye dokunan her migration'dan sonra
  `dotnet ef migrations script <önceki> <bu>` ile SQL'i üret ve oku; gerekirse elle yaz (yeni sütun →
  doldur → eskiyi düşür). Emsal: `REST319_ModifierSelection_ValueObject`.
- **Migration betiği sütunu ekleyip AYNI batch'te dolduramaz.** `AddColumn` + ardından `Sql("UPDATE …
  SET [YeniSütun] …")` yazan bir migration `database update` ile sorunsuz geçer (EF her komutu ayrı
  gönderir), ama `dotnet ef migrations script` çıktısı tek batch olduğu için SQL Server betiği
  derlerken *"Invalid column name"* verir — yani **uygulamayla deploy eden görmez, betikle deploy
  eden çuvallar**. Backfill'i `EXEC(N'…')` içine al (emsal: `REST319_ModifierSelection_ValueObject`
  doğru, `REST319_BranchBox_Activation_State` yanlış). Kolon ekleyen + dolduran her migration'dan
  sonra betiği üretip çalıştırarak dene.
- **Modelde olup hiçbir migration'ın üretmediği sütun, ancak TEMİZ veritabanında patlar.** EF,
  `HasOne(x => x.Y).WithMany()` (parametresiz) yazıldığında karşı taraftaki koleksiyonu
  (`Y.Xs`) İKİNCİ bir ilişki sanıp gölge `YId1` yabancı anahtarı ekler. Sütun mevcut
  veritabanlarında elle oluşmuşsa yıllarca fark edilmez; migration'larla kurulan yeni bir
  veritabanında (kutu!) o tabloya yapılan HER sorgu *"Invalid column name 'YId1'"* ile düşer.
  Ters navigasyon varsa `WithMany(x => x.Xs)` ile açıkça bağla. Emsal:
  `StockTransaction.Ingredient` (REST-320).
- **Kök entity'nin anahtarını `dbContext.Add`'den ÖNCE yaz.** Sonradan yazmak (Add → değer atama)
  owned çocukların yabancı anahtarını kökün o anki GEÇİCİ anahtarına bağlar; anahtar değişince
  çocuklar başka sahibi gösterir. Sahibiyle aynı satıra yazılan owned tekil referansta (table
  splitting, ör. `TenantProfile.BillingAddress` → `BillingAddress_*`) sonuç, aynı tabloya hem INSERT
  hem UPDATE planlanması ve UPDATE'in sıfır satır etkilemesidir — hata `AbpDbConcurrencyException`
  kılığında gelir, oysa eşzamanlılıkla ilgisi yoktur (bkz. `BootstrapRowSerializer.Insert`).
- **Tip başına ayrı `SaveChanges` yapıyorsan yabancı anahtar sırasını SEN kurmalısın.** Tek
  `SaveChanges` içinde EF komutları FK'ye göre sıralar; her tipi ayrı kaydeden bir yazım yolunda
  (bootstrap: `IDENTITY_INSERT` oturumda tek tabloda açık kalabildiği için mecburen böyle) bu
  güvence yoktur ve bağımlı tip önce yazılırsa FK ihlaliyle düşer. **Testler göstermez:** test
  host'unun SQLite'ı yabancı anahtarları zorlamıyor. Emsal: `RowSectionImporter.SortByDependencyAsync`.
- **Arka plan worker'ında repository okuması kiracı/şube bağlamı İSTER.** `CreateScope` +
  `ICurrentTenant.Change` + `ICurrentOrganizationUnit.Change` + UoW kurulmazsa `IMultiOrganizationUnit`
  filtresi satırı gizler ve sorgu "yok" der. Belirti yazma tarafında patlar: "aynı paket için ikinci
  koşu açılmaz" gibi bir kural sessizce çalışmaz, her tur yeni satır eklemeye çalışıp unique index'e
  çarpar; üstelik hata yolunda durumu yazan kod da aynı sebeple kaydı bulamayıp **asıl istisnayı
  örter**. Desen: `SyncCommandMetricsProvider`, `BootstrapOrchestrator.RunOnceAsync`.
- **Önek bazlı beyaz liste bir yüzey sınırı DEĞİLDİR — ve komşu controller'ları da yutar.**
  `ApiAllowListMiddleware` yolu `StartsWithSegments` ile eşliyor; `/api/products` listeye
  girdiğinde yalnız `ProductController`'ın 19 yazma fiili değil, aynı öneki paylaşan
  `api/products/categories`, `api/products/departments`, `api/products/settings` ve
  `api/products/{id}/organization-units` controller'larının yazmaları da açılıyor. Envanteri
  "beyaz listede kaç önek var" diye çıkarmak yanıltıcıdır; **fiilî route tablosunu okumak**
  gerekir (`IActionDescriptorCollectionProvider`, bkz. `BranchBoxRouteContract_Tests`). Gerçek
  sınır derleme zamanıdır: modülü bütün olarak referanslamak onun TÜM controller'larını map'ler,
  o yüzden yüzey `*.BranchBox.HttpApi` diliminde tutulur (REST-325).
- **Yüzey ayrımının ekseni fiil değil, "şube LAN'ında yayınlanabilir mi"dir.** Katalogda ikisi
  örtüşüyor ama `OrderController` baştan sona yazma olduğu hâlde kutu dilimindedir,
  `OrderReportController` baştan sona okuma olduğu hâlde aynı dilimdedir. Ayrımı "okuma/yazma"
  diye adlandırmak (`*QueryController`) ekseni yanlış etiketler; bulut dilimindeki sınıf
  `*AdminController` ekini alır — yetki seviyesi değil, **yüzey işareti**. Route önekleri iki
  tarafta aynı kalır, istemci sözleşmesi değişmez.
- **Bir test projesine HttpApi referansı eklemek NU1605 ile düşer.** Paket sürümleri projeler
  arasında elle pinlenmiş ve hizasız (ör. `Volo.Abp.AspNetCore.Mvc` kimi projede 10.0.2, kimi
  projede 10.0.3); `common.props` bunu merkezîleştirmiyor. Yeni bir proje referansı eklerken
  hata "downgrade algılandı" der ve çözümü çağıran projedeki pini yükseltmektir.
- **`AbpDbContextOptions.Configure<T>` varsayılan `Configure`'u o tip için İPTAL eder.** ABP ya
  tipe özel eylemi ya varsayılanı çalıştırır, ikisini birden değil. Tek bir context'e interceptor
  eklemek için `Configure<WebDbContext>` yazmak `UseSqlServer()`'ı düşürür ve uygulama açılışta
  *"No database provider has been configured"* ile ölür — build yeşil. Tipe özel eylemde
  sağlayıcıyı yeniden seç (REST-328'de böyle kırıldı).
- **ABP DbContext'i modül assembly'sinden tarar:** DbContext'i modül olmayan bir projeye
  taşırsan konteynere kaydedilmez; `[ReplaceDbContext]` sessizce devre dışı kalır.
- **Tenant resolver:** `AddDomainTenantResolver` kendini `Insert(1)` ile araya sokar;
  resolver'lar `UseUnitOfWork`'ten **önce** çalışır — içinde repository'e dokunmak patlar.
- **`ICurrentOrganizationUnit` Singleton + AsyncLocal olmak zorunda.** Scoped yapılırsa EF
  query filter closure'ı ilk isteğe kilitlenir, herkes o şubenin verisini görür.
- **Türkçe collation:** SQL `UPPER('i')` → `İ`, .NET `ToUpperInvariant()` ile uyuşmaz.
  Normalizasyonu uygulamada yap; ham SQL'de literal kullan.
- **`MapStaticAssets` manifesti build zamanında üretilir:** build'den *sonra* `wwwroot`'a
  kopyalanan dosyalar sessizce 200/`text/html` döner. Sıra: kopyala → build.
- **Antiforgery:** header `RequestVerificationToken`; `XSRF-TOKEN` çerezi yalnızca
  `/api/abp/application-configuration` çağrılınca set edilir; bearer token filtreyi atlar.
- **`ForwardedHeaders`:** `KnownProxies`/`KnownIPNetworks` `Clear()` edilip boş bırakılırsa
  her forwarded başlığa güvenilir (host spoofing).
- **Parola sıfırlama atomik değil:** `RemovePassword` + `AddPassword` çifti, zayıf parolada
  kullanıcıyı parolasız bırakır.
- **ABP `IdentityUser`'ın korumalı ctor'u koleksiyonları KURMAZ.** Katalog applier'ındaki
  `Activator.CreateInstance(typeof(T), nonPublic: true)` deseni bu tipte çalışmaz: `Roles` ve
  `OrganizationUnits` null kalır, `Roles`/`OrganizationUnits` setter'ları dış assembly'ye kapalıdır
  ve ilk `AddRole` çağrısı `NullReferenceException` verir. Genel ctor
  (`new IdentityUser(id, userName, email)`) koleksiyonları kurar; kalan alanlar yine
  `CurrentValues.SetValues` ile yazılır. Aynı tuzağın ikinci yüzü sorgu tarafında: `Roles` ve
  `OrganizationUnits` `OwnsMany` DEĞİL ayrı navigasyondur, `Include` yazılmazsa materyalize edilen
  kullanıcıda null gelir — sorgu derlenir, test çalıştırılana kadar görünmez.
- **ABP yetki verisi damgayla delta'ya UYGUN DEĞİL.** `PermissionGrant` hiçbir denetim alanı
  taşımaz (`Entity<Guid>`); `IdentityRole`'da `LastModificationTime` yoktur ve soft delete
  değildir. `LastModificationTime ?? CreationTime` üzerinden delta kurmak bunlarda sessizce
  yanlış çalışır: geri alınan izin ve silinen rol kopyada sonsuza dek yaşar. Bu iki küme tam
  gönderilip aynalanmak zorunda (bkz. REST-297). Bir tipe delta kurmadan önce
  `IHasModificationTime`/`ISoftDelete` gerçekten var mı diye bak — varsayma.
- **`.gitignore`'daki `**/packages/*` kaynak klasörünü yutar.** Windows'ta `core.ignoreCase`
  açık olduğu için kural `apps/…/Updater/Packages/` klasörüyle de eşleşir; `git add -A` o dosyaları
  sessizce atlar, çalışma makinesinde her şey derlenirken **temiz klon derlenmez**. REST-309'un
  imzalı paket hattı altı dosyayla birlikte bu yüzden depoya hiç girmemişti. Yeni bir klasör
  eklediğinde `git status --ignored` ile ya da `git check-ignore -v <yol>` ile kontrol et.
- **Ara katmanı taşımak yetmez, onu BESLEYEN kaydı da taşı.** `SessionLockEnforcementMiddleware`
  kutuya eklendiğinde sessizce etkisiz kaldı: kutu `UseDynamicClaims()` çağırıyordu ama
  `SessionLockDynamicClaimsContributor` yalnızca `WebModule`'de kayıtlıydı, dolayısıyla claim hiç
  oluşmuyordu ve kilitli kullanıcı her yere erişebiliyordu. Hata yok, log yok — yalnızca
  entegrasyon testinde 423 yerine 204 görülünce çıktı. Bir zorlamayı yeni bir host'a taşırken
  claim katkı sağlayıcısı, ayar tanımı, seed ve `[DependsOn]` kayıtlarını da tara; zorlama ile
  onu besleyen kayıt aynı modülde dursun.
- **Lokalizasyonda ADLI yer tutucu `IStringLocalizer[ad, arg]` ile çalışmaz.** ABP,
  `BusinessException`'ın `WithData("X", …)` verilerini kaynak metindeki `{X}` ile eşleştirir; ama
  aynı metni bir ara katmandan `_localizer[kod, deger]` ile almak `string.Format`'a düşer ve
  `{X}` üzerinde **FormatException** verir. Aynı kaynak metni hem istisna hem ara katman
  kullanıyorsa, ara katmanda `.Value` alıp `{X}`'i elle değiştir.
- **İstisna atan yolda yazılan sayaç/denetim kaydı GERİ ALINIR.** `BusinessException` isteğin iş
  birimini geri alır; `autoSave: true` ile yazılmış olsa bile başarısız deneme sayacı ve denetim
  satırı kaybolur. Yani "3 yanlış PIN'de kilitle" kuralı üretimde hiç dolmaz, denetim izi de
  yalnız BAŞARILI işlemleri gösterir. Böyle yazımlar kendi iş biriminde yapılmalı:
  `_unitOfWorkManager.Begin(requiresNew: true, isTransactional: false)` + `CompleteAsync()`.
  **Testler bunu göstermez:** test host'ları `AddAlwaysDisableUnitOfWorkTransaction()` kullanıyor,
  yani yeşil test yanlış sebeple yeşil olur. Sayaç/audit yazan bir yol yazdıysan geri alma
  davranışını kod okuyarak doğrula. **Çözümün hemen ardından gelen ikinci tuzak:** ayrı UoW'da
  yazdıktan sonra AYNI dış iş biriminde okumak **eski değeri** verir — dış `DbContext`'in change
  tracker'ı güncellenmez. Üretimde görünmez (çağıran zaten istisna atar), ama testi doğrudan
  kırar; testi gerçek kullanım gibi böl: yaz → UoW'u bitir → yeni UoW'da oku.
- **Replay sonuç karşılaştırması KOD SÜRÜMÜ farkını görmez.** `SyncReplayRegistry.ValidateResult`
  kutunun sonucuyla bulutun yeniden hesapladığı sonucu (`totalAmount`, satır alanları,
  `selectedModifiers`) karşılaştırıyor; `ReplayCatalogGuard` ise yalnız **katalog verisini**
  doğruluyor. Tutarı etkileyen bir domain düzeltmesi yapıldığında kutu ile bulut farklı sürümdeyse
  o satış `ReplayResultMismatch` ile **kalıcı** reddedilir (`Reject(permanent: true)`) — çevrimdışı
  satış buluta hiç giremez. Testler göstermez, iki taraf da aynı derlemeyi kullanır. Hesabı
  değiştiren düzeltmeden önce "bu davranışı tetikleyen veri sahada var mı?" diye sor; varsa
  `ReplayContext` ile eski davranışı koru ya da kutuları önce güncelle.
- **`[SyncCommand]`'da "kimliği sonuçtan al" ≠ "oluşturma komutu".** Descriptor, oluşturma
  komutuna `expectedOwnershipVersion: 0`, diğerlerine güncel sürümü yazar. Kimlik argümanı almayan
  bir mutasyon (`CloseBusinessDay`) `AggregateIdFromResult = true` taşır ama oluşturma değildir;
  `CreatesAggregate = false` yazılmazsa bulut `Ownership:VersionMismatch` ile **kalıcı** reddeder.
  Belirti: gün kutuda kapanır, bulutta sonsuza dek açık kalır, sonraki gün açılışı
  `PreviousDayNotClosed` alır. Unit test ve build yeşildir.
- **Replay sonucundaki her zaman alanı iki tarafta AYNI kaynaktan gelmeli.** Kutu komut sonucunu
  (`creationTime` dâhil) dondurur, bulut tick eşitliğiyle karşılaştırır. Alan "kaydın eklendiği an"
  (ABP audit) ya da kutu saatinin ham UTC'si olursa alt kayıt üreten her komut kalıcı
  `ResultMismatch` alır — testler göstermez, çünkü test payload'ları elle yazılır. Kaynak:
  `ReplayContext.CurrentOperationTime` (kutuda yakalanan, bulutta `OccurredAt`);
  `ReplayAwareAuditPropertySetter` oluşturma zamanını buna bağlar. `IBranchBoxClock.Now` **UTC**,
  ABP `IClock` **yerel** döner; operasyon zamanı `SyncCommandInterceptor`'da IClock türüne çevrilir.
- **Aynı girdi iki alt sistemde farklı yorumlanıyorsa bu bir hatadır, özellik değil.** Modifier
  seçim listesi buna emsal: fiyat tarafı ham listeyi dolaşıp ek ücreti kopya sayısınca topluyordu,
  stok tarafı (`ProductConsumptionResolver`) `Contains` sorgusuyla küme kullandığı için bir kez
  düşüyordu. "Bilinçli özellik mi?" sorusunun en hızlı cevabı: aynı girdiyi tüketen DİĞER alt
  sistemi oku.
- **Açık siparişin reçetesini fire anında yeniden çözme.** Merkez reçeteyi satır eklendikten
  sonra değiştirirse aynı sipariş farklı stok sonucu üretir. Satır ekleme anında reçete
  sürümlerini ve modifier uygulanmış nihai tüketimi `OrderLineConsumptionPlan` içinde dondur;
  önce üretim bayrağını aç, kullanım bayrağını eski açık satırlar boşalmadan açma
  (REST-327, `DEFINITION-SYNC.md`).
- **`SaveChangesInterceptor`, EF bulk/ham SQL yazımlarını görmez.** REST-328 katalog/kimlik
  outbox'ı tracked entity yazımlarını aynı transaction'da yakalar; `ExecuteUpdate`,
  `ExecuteDelete` veya ham SQL ile yeni bir üretim yolu açarsan değişiklik sessizce feed dışı
  kalır. Böyle bir yol ya tracked yazıma dönmeli ya aynı transaction'a açık outbox sinyali
  eklemelidir (`modules/restaurant.sync/CHANGE-FEED.md`).
- **Guard'ı atlayan bayrak, guard'ın İÇİNDEKİ her kuralı atlar.** `overrideBranchFreeze` adı
  "stok dondurmayı atla" diyordu ama `EnsureStockOperationsAllowedAsync` çağrısının tamamını
  atlıyordu — yani cutover kilidini ve şubenin sahipliğini de. Sayım onayı bu bayrakla çağrıldığı
  için guard'sız bir yazma yolu vardı ve **testler yeşildi** (bayrağın var olan testleri tam da
  atlamayı doğruluyordu). Bir bypass bayrağı eklerken/okurken sor: atlanan METOT mu, o metottaki
  TEK kural mı? Atlanan yol, guard'ın geri kalanını ayrıca çağırmalı.
- **Bir durum satırı bootstrap paketine giriyorsa, paketin ÜRETİLDİĞİ ANDAKİ hâliyle girer.**
  `BranchOperationState` cutover kilidi konduktan sonra export edildiği için kutuya giden kopyada
  `CutoverLockedAt` dolu geliyor; kutu tarafında kilidi kaldıran hiçbir akış yok, dolayısıyla
  aktive edilen kutu kendi veritabanında satış yapamaz hâle gelirdi. Belirti sahada çıkar: bulut
  tarafı tamamen doğru görünür. Pakete giren her "canlı durum" satırı için sor: bu alanın kutudaki
  karşılığı ne, kim sıfırlıyor? Çözüm REST-321'de kuralı **yazma otoritesine** bağlamak oldu
  (bkz. ADR.md) — kilit ve sahiplik bulut tarafının kurallarıdır.
- **Bir uç noktayı taşırken ona bağlı KORUMALARI da taşı.** `IssueEnrollmentToken`/`RotateCredential`
  host yüzeyine taşındığında `[DisableAuditing]` metotla birlikte gitti ama bunu doğrulayan smoke
  testi eski tipe bakmaya devam ediyordu — derleme hatası verdiği için fark edildi; vermeseydi
  kimlik sırrı yeni yüzeyde sessizce denetim kaydına girerdi. Uç taşırken şu üçlüyü tara:
  `[DisableAuditing]`/`[AllowAnonymous]` gibi öznitelikler, izin politikası, ve o korumayı
  doğrulayan test. (Aynı ailenin başka bir yüzü: [ara katman + claim kaydı](#) — zorlamayı taşırken
  onu besleyen kaydı da taşı.)
- **System.Text.Json Türkçe karakteri `\uXXXX` olarak kaçışlar; bayt sınırı kaçışlanmış boyutla ölçülür.**
  Varsayılan kodlayıcı (`PostAsJsonAsync` dâhil) ASCII dışı her karakteri altı bayta çıkarır;
  256 karakterlik Türkçe bir özet 1,5 KB olur. Karakter sayısıyla hesaplanan bir gövde sınırı
  (REST-330 heartbeat: 16 KiB, `RequestSizeLimit`) ASCII testte yeşil kalır, sahada Türkçe hata
  metniyle aşılır ve istek reddedilir — heartbeat reddi kutuyu bulutta çevrimdışı gösterir.
  Sınırı gönderen tarafta `JsonSerializer.SerializeToUtf8Bytes(..., JsonSerializerOptions.Web)`
  ile ölç ve önce serbest metni at (bkz. `BranchBoxHeartbeatPayloadGuard`).
- **ABP blob kabı varsayılan olarak KİRACIYA bağlıdır.** `IsMultiTenant` varsayılanı `true`:
  blob o anki kiracının yoluna yazılır ve yalnız o kiracı bağlamında bulunur. Host'un yüklediği
  ortak bir dosya (REST-331 release paketi) kiracı bağlamında indiren kutuya "yok" görünür —
  build ve host tarafı testleri yeşil kalır. Filonun ortak malı olan kap için
  `Containers.Configure<X>(c => c.IsMultiTenant = false)` yaz (bkz. `DevicesApplicationModule`).
- **`IObjectMapper` ile `IObjectMapper<TModule>` aynı şey değil.** `AppService.ObjectMapper`
  modüle özel olanı çözer; bir eşlemeyi AppService dışına (yardımcı sınıfa) çıkarıp düz
  `IObjectMapper` enjekte edersen ABP *"No object mapping was found"* der. Build yeşildir, hata
  ancak o yol çalıştırılınca çıkar. Eşlemeyi AppService dışına taşıyorsan
  `IObjectMapper<XApplicationModule>` enjekte et.
- **Kutuda `BackgroundService` döngüsünden kaçan istisna KUTUNUN TAMAMINI durdurur.**
  `BackgroundServiceExceptionBehavior` varsayılanı `StopHost`: bulut kapalıyken tek bir senkron
  worker'ın `HttpRequestException`'ı çevrimdışı satışı da bitirir. Servisin "hataları içeride
  yakalıyorum" demesi yetmez — HTTP zaman aşımı `TaskCanceledException`'dır ve
  `when (ex is not OperationCanceledException)` filtresinden geçer. Her worker döngüsü
  `catch (OperationCanceledException) when (stoppingToken...)` + `catch (Exception)` ile sarılır
  (emsal: `CatalogSyncWorker`; `BranchCommandWorker` ve `DefinitionSyncWorker` bu yüzden düştü).
- **Kutunun yazdığı her dosya `data/`, `identity/` ya da `logs/` altında olmalı.** Kurulumda
  servis `LocalService` olarak çalışır ve `install-service.ps1` yalnız bu üç dizine Modify verir;
  kök ve kökteki `state/` (updater'ın bakım işareti) salt okunurdur. Başka yere yazan kod
  `UnauthorizedAccessException` alır ve kutu tarafındaki `catch` bunu uyarıyla yutar: geliştirme
  makinesinde ve testte her şey çalışır. Emsal: saat durumu `state/clock-state.json`'a yazılıyordu,
  monoton saat yeniden başlatmada sıfırlanıyordu (şimdi `data/state/`). Yeni kalıcı dosya
  eklerken yolu `BranchBoxPaths`'te bu üç kökten birine bağla.
- **Kutuda çalışan betikler Windows PowerShell 5.1'dir, geliştirme makinesi pwsh 7.** Temiz kutuda
  PowerShell 7 yok; 7'de geçen betik 5.1'de üç yerden kırılır: (1) BOM'suz UTF-8 dosya ANSI okunur —
  Türkçe metin bozulur, `—` (E2 80 94) içindeki 0x94 bayt `”` sayılıp tırnak kapatır; (2) .NET Core
  API'leri yoktur (`Path.TrimEndingDirectorySeparator` 5.1'de "method not found"); (3) `New-EventLog`
  7'de, `-SkipCertificateCheck` 5.1'de yoktur — `[EventLog]::CreateEventSource`, `curl.exe -k` iki
  sürümde de çalışır. (4) 5.1 dış programa boş argümanı HİÇ geçirmez ve iç tırnaklı argümanı
  kaçışlamadan tırnağa sarar: `sc.exe config … password= ""` düşer, `binPath= "\"exe\" --root …"`
  bozulur (canlıda yaşandı) — servis ayarını `Win32_Service.Change` (CIM) ile yaz. Hesap adları (`NT AUTHORITY\LOCAL SERVICE`) yerelleştirilmiş Windows'ta
  çözülmeyebilir; ACL'de SID kullan. Betikte göreli yolu `[IO.Path]::GetFullPath` ile ÇÖZME: `cd`
  .NET'in süreç dizinini değiştirmez, yönetici PowerShell'de yol `System32`'ye gider (canlıda
  yaşandı); `$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath` kullan.
  `etc/branchbox/install-service.ps1`/`uninstall-service.ps1`'e
  dokunduysan BOM'u koru ve iki sürümle `Parser::ParseFile` çalıştır.
- **İlk kurulumda kutunun SQL login'i ve TLS sertifikası yoktur; ikisi de updater health'ini düşürür.**
  Kutu `LocalService`, agent `LocalSystem` olarak bağlanır ve SQL Server'da varsayılan login'leri
  yoktur; geliştirme makinesinde süreç kullanıcının kendi kimliğiyle koştuğu için görünmez.
  Sertifikasız kutuda `https://127.0.0.1:8443/health` TLS kuramaz. Kurulum `provision-database`
  adımı ve geçici sertifika (`identity/lan-cert/bootstrap`) ile bunu çözer; yeni bir kurulum yolu
  yazarken ikisini de atlama.
- **`IUnitOfWorkManager.Begin(requiresNew: true)` varsayılanda transaction AÇMAZ.** İçinde
  `autoSave: true` ile yazılan satır hemen kalıcı olur, kalan yazım iş birimi tamamlanırken düşerse
  geri alınmaz. "Veriyi uygula + imleci/sürümü ilerlet" yapan her yerde `isTransactional: true` şart;
  yoksa düşen tur sürümü ilerletir ve kutu değişikliği bir daha istemez (katalog senkronu VM testinde
  böyle kilitlendi). Testler göstermez: test host'u transaction'ı kapatır.
- **Kopya/replikasyon yazımında soft delete filtresini KAPAT.** Bulut silinmiş kaydı `IsDeleted=true`
  gönderir, kutu öyle saklar; sonraki gelişte `FindAsync` onu göremez, uygulayıcı yeniden ekler ve
  birincil anahtar ihlaliyle bütün tur düşer (silinmiş barkodlu tek ürün katalog kanalını durdurdu).
  `using (_dataFilter.Disable<ISoftDelete>())` (bkz. `CatalogSnapshotApplier`). Testi iki AYRI iş
  biriminde yaz; aynı iş biriminde change tracker satırı bulur ve hata gizlenir. Kimlik
  uygulayıcısında iki ayrı yüzü var: bulut silinmiş kullanıcıyı tam snapshot'ta HER SEFERİNDE
  yeniden gönderir (ikinci tam snapshot `AbpUsers.Id` ihlali), kaldırılıp yeniden tanımlanan PIN
  (`UserPin.Id == UserId`) aynı anahtarla eklenmeye çalışılır. Filtreyi kapatınca silinmiş satırı
  **canlandırmayı** da yaz: "hash değişmedi" gibi bir kısa devre silinmiş satırı silinmiş bırakır.
  Gönderen tarafta tersi: silinmiş kökü göndermek için kapatılan filtre, aynı kapsamda okunan
  YARDIMCI tipi de açar — silinmiş PIN'in hash'i kutuya aktif PIN olarak gidiyordu. Kapsamdaki her
  sorguya sor: silinmiş satır burada da gitmeli mi? Gitmemeliyse `!x.IsDeleted` açıkça yaz.
- **Senkron turunun kilidi yalnız Singleton serviste çalışır.** Kutu açılışında kanal worker'ı ile
  başlangıç orkestratörü aynı `RunOnceAsync`'i eşzamanlı koşturur; iki tur aynı durum satırını aynı
  `ConcurrencyStamp` ile okur ve ikinci güncelleme `AbpDbConcurrencyException` (beklenen 1, etkilenen 0)
  verir. `ITransientDependency` servisteki örnek alanı `SemaphoreSlim` her tüketiciye ayrı kilit
  demektir. Yeni kanal servisi: `ISingletonDependency` + tur başına kilit (bkz. `CatalogSyncService`,
  `IdentitySyncService`).
- **Kiracı genelindeki bir kaydın şubeye ait bir kaydı göstermesi kutuda FK ihlalidir.** Kutu yalnız
  kendi şubesinin verisini alır; varyantın `DepartmentId`'si başka şubenin departmanını gösterince
  Merkez dışındaki her şubenin kutusu ilk katalogda düştü. Bulut, şube kapsamındaki referansı kutunun
  şubesine göre süzmeli (boş göndermek). SQLite test host'u FK zorlamaz; ancak gerçek SQL Server'da görünür.
- **Katalogun iki yolu (değişiklik akışı / damgalı delta) aynı kapsamı görmeli.** Akış
  `SyncChangeOutboxCaptureInterceptor`'daki bütün alt tabloları yakalar; varsayılan delta yalnız ürün
  ve bileşen damgasına bakıyordu, fiyat/şube satış durumu/barkod kutuya hiç gitmiyordu (fiyat farkı
  replay'de kalıcı ret demektir). Bir alt tabloyu bir yola eklerken diğerini de güncelle.
- **Yeni açılan sürümün ilk çalıştırması çok yavaştır; updater süreleri buna göre.** Kendi .NET'ini
  taşıyan paket soğukta 126 sn, sıcakta 4 sn açıldı (VM, Defender); eski ortak 2 dk sınırı her
  güncellemeyi geri aldırdı. **`tools/` sürüm paketiyle güncellenmez**: updater düzeltmesi sahaya ancak
  `install-service.ps1` yeniden çalıştırılınca ulaşır.
- **Kutunun kayıtları olay günlüğünde `.NET Runtime` kaynağındadır**, `Restaurant BranchBox` değil:
  kutu bootstrapper'ın alt süreci olduğu için .NET'in varsayılan kaynağına yazar. `Restaurant*` ile
  filtreleyen sorgu hiçbir şey bulamaz ve "kutu günlük tutmuyor" sanılır.
- **curl, `*.localhost` adlarını `hosts` dosyasına bakmadan loopback'e çözer.** Kutu (.NET) ve
  `Test-NetConnection` Windows çözümünü kullanır. VM'den geliştirme bulutuna bağlantıyı
  `Invoke-WebRequest` ile sına; curl `HTTP 000` verir.
- **Kiracıya sızıntı = P0.** Kiracı/şube sınırını delen her bulgu özellik işinden önce gelir.

## İş bitiminde öğrenme turu

"Bitti" demeden önce sor: **bu işte kodu okuyarak öğrenilemeyecek ne öğrendim?**

- **Mimari karar** → [ADR.md](ADR.md), sonra codebase-memory ADR aynasına yansıt.
- **Framework tuzağı / canlıda doğrulanmış sürpriz** → yukarıdaki liste + `project` memory.
- **Çalışma tarzı kuralı** → bu dosya + `feedback` memory.
- **Sadece koddan okunabilen şey** → hiçbir yere; repo ve git zaten söylüyor.

Öğrenilen yoksa zorlama. Not: `index_repository` codebase-memory ADR'sini silebilir —
reindex öncesi `get`, sonrasında `update`. Kanonik kaynak her hâlükârda `ADR.md`.
