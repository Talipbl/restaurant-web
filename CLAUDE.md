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
- **`[ExposeServices]` somut tipi kaydetmez.** `IncludeSelf = true` yazılmadıkça sınıfın kendisi
  konteynere girmez; birden çok arayüz verildiğinde ABP **ilkini** implementasyona bağlar,
  kalanları ona yönlendirir (yani singleton örnek paylaşılır). Testte somut tipi çözmeye
  çalışmak `ComponentNotRegisteredException` verir — arayüz üzerinden çöz.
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
  export/import. Aynı tuzak testte sunucu tarafı sertifika kurarken de çıkar.
- **EF, nullable kolonlu unique index'e sessizce `IS NOT NULL` filtresi ekler.** `HasIndex(x => new { x.A, x.NullableB })`.`IsUnique()` yazınca üretilen migration `filter: "[NullableB] IS NOT NULL"` içerir; yani **B'nin null olduğu satırlar benzersizlik korumasının dışında kalır** ve istediğin tekillik garantisi tam da en çok güvendiğin yerde yoktur. Build ve testler bunu göstermez, ancak migration'ı okuyunca fark edilir. SQL Server unique index'te NULL'ları birbirine eşit sayar; `.HasFilter(null)` ile filtreyi kaldırmak doğru davranışı verir. Nullable ayrımlı unique index yazdıysan **migration'daki `filter:` satırını gözle doğrula**.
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
- **Kiracıya sızıntı = P0.** Kiracı/şube sınırını delen her bulgu özellik işinden önce gelir.

## İş bitiminde öğrenme turu

"Bitti" demeden önce sor: **bu işte kodu okuyarak öğrenilemeyecek ne öğrendim?**

- **Mimari karar** → [ADR.md](ADR.md), sonra codebase-memory ADR aynasına yansıt.
- **Framework tuzağı / canlıda doğrulanmış sürpriz** → yukarıdaki liste + `project` memory.
- **Çalışma tarzı kuralı** → bu dosya + `feedback` memory.
- **Sadece koddan okunabilen şey** → hiçbir yere; repo ve git zaten söylüyor.

Öğrenilen yoksa zorlama. Not: `index_repository` codebase-memory ADR'sini silebilir —
reindex öncesi `get`, sonrasında `update`. Kanonik kaynak her hâlükârda `ADR.md`.
