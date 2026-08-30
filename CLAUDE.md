# CLAUDE.md — Restaurant.Web çalışma kuralları

Bu dosya, bu repoda çalışan her Claude oturumu için geçerli kuralları içerir.
Mimari kararlar burada değil, kök dizindeki **[ADR.md](ADR.md)** dosyasındadır.
Nasıl çalıştırılır bilgisi **[README.md](README.md)** dosyasındadır. Buradaki içerik
yalnızca *çalışma tarzına* dairdir; üçünü birbirine kopyalama.

## Dil

Kullanıcıya verilen tüm cevaplar **Türkçe** yazılır — kullanıcı hangi dilde yazarsa
yazsın, ilk mesajdan itibaren, araç çağrısı anlatımları ve özetler dâhil. Kod,
tanımlayıcılar ve commit mesajları kodda zaten var olan konvansiyonu izler
(yeni kod yorumları Türkçe).

## Commit ve git

- **Otomatik commit atma.** Bir story/bugfix bitince (build ve testler geçse bile)
  dur ve durumu raporla. Yalnızca kullanıcı açıkça "commit at" dediğinde commit at;
  o izin yalnızca o commit için geçerlidir.
- **`git stash` kullanma.** "Bu hata benden mi kaynaklanıyor?" sorusunu cevaplamak
  için asla stash'leme — commit edilmemiş saatlerce çalışmayı sessizce kaldırır.
  Sırasıyla: (1) stack trace dokunduğun dosyalara değiyor mu bak, (2) `git diff` /
  `git log -p` incele, (3) gerçekten baseline gerekiyorsa `git worktree add` ile
  **ayrı klasörde** kontrol et.
- Commit edilmemiş çalışmayı riske atabilecek her komuttan önce `git status`.
- Branch adları Jira issue anahtarıdır (`REST-266`, `FED-160`). Ana dal `master`.

## Doğrulama: ne zaman tarayıcı, ne zaman test

Doğrulamadan önce isteği sınıflandır:

| İstek tipi | Doğrulama |
| --- | --- |
| **Geliştirme / yeni davranış** | Test sınıfı yaz; pratik değilse başarılı build + kod incelemesi yeter. Tarayıcı açma. |
| **Bug fix** | Canlı tarayıcı testi yap — hatayı fiilen üret ve düzeldiğini doğrula. |

Belirsizse tarayıcıya varsayılan olarak gitme, sor.

### Build ve test komutları

```bash
dotnet build Restaurant.Web.slnx
```

Dikkat: `*.Tests` projeleri `.slnx` içinde Debug yapılandırmasında **build dışı**
bırakılmıştır — solution build'i testleri derlemez. Test çalıştırırken projeyi
doğrudan hedefle:

```bash
dotnet test modules/restaurant.shared/Restaurant.Shared.Tests/Restaurant.Shared.Tests.csproj
```

Şema + seed:

```bash
dotnet run --project Restaurant.Web -- --migrate-database
```

## Kodlama konvansiyonları

- **İş kuralı `*Manager` domain servisinde**, AppService ince kalır. Testlerin
  ağırlığı `*.Tests/DomainServices` altında.
- **HTTP controller elle yazılır.** ABP conventional auto-routing kapalı; AppService
  yazmak endpoint üretmez. `*.HttpApi/Controllers` altına controller ekle ve
  Swagger'da fiilen gördüğünü doğrula.
- **Mapping'de boilerplate yok.** Bire bir eşlemeler için tanım yazma, Mapster
  convention'ına güven; yalnızca hesaplanmış/farklı isimli/düzleştirilmiş alanları
  tek bir `IRegister` sınıfında tanımla. Kaynağı olmayan alan için `Ignore` yazma.
  Çağrı yerlerinde daima `ObjectMapper.Map<TSource,TDestination>(...)` kullan,
  `.Adapt<>()` **kullanma** — farklı `TypeAdapterConfig`'e baktığı için hesaplanmış
  alanları sessizce boş bırakır. Mapster runtime'da derlendiği için başarılı build
  eşlemenin doğruluğunu kanıtlamaz; eşlemeyi fiilen çalıştıran bir doğrulama yap.
- **Ayar mı entity mi:** davranışı değiştiren, kiracı bazında açılıp kapanan şey ABP
  **Setting**; kiracıya ait olgusal veri **entity**. Referans örnek: onboarding (REST-266).
- **Davranış değiştiren yenilik varsayılan kapalı** gelir; önce backfill çalışır,
  sonra flag açılır.
- **Lokalizasyon:** kullanıcıya görünen her metin `tr/en/ru` üçlüsüne eşzamanlı
  eklenir; hata kodları `*ErrorCodes` sabitlerinden gelir.
- **Framework'ü yeniden yazma.** ABP'de hazır çözüm var mı diye önce bak
  (bilinmeyen host 404'ü, host-only izin engeli, antiforgery — hepsi ABP'de mevcut).

## Sık çarpılan tuzaklar

Bu projede tekrar tekrar zaman kaybettiren, koddan okunamayan davranışlar:

- **ABP ayar satırını siler:** varsayılana eşit değer yazınca satır silinir.
  "Yazıldı mı" sinyali gerekiyorsa `forceToSet` şart.
- **Tenant resolver:** `AddDomainTenantResolver` kendini `Insert(1)` ile araya
  sokar; resolver'lar `UseUnitOfWork`'ten **önce** çalışır — resolver içinde
  repository'e dokunmak UoW olmadan patlar.
- **Şube filtresi `ICurrentOrganizationUnit` Singleton + AsyncLocal olmak zorunda.**
  Scoped yapılırsa EF query filter closure'ı ilk isteğe kilitlenir ve herkes o
  şubenin verisini görür.
- **Türkçe collation:** SQL `UPPER('i')` → `İ`, .NET `ToUpperInvariant()` ile
  uyuşmaz; ham SQL'de literal kullan.
- **`MapStaticAssets` manifesti build zamanında üretilir:** build'den *sonra*
  `wwwroot`'a kopyalanan dosyalar sessizce 200/`text/html` döner. Sıra: kopyala → build.
- **Antiforgery:** header adı `RequestVerificationToken`; `XSRF-TOKEN` çerezi yalnızca
  `/api/abp/application-configuration` çağrılınca set edilir; bearer token filtreyi atlar.
- **`ForwardedHeaders`:** `KnownProxies`/`KnownIPNetworks` `Clear()` edilip boş
  bırakılırsa her forwarded başlığa güvenilir (host spoofing).
- **Parola sıfırlama atomik değil:** `RemovePassword` + `AddPassword` çifti, zayıf
  parolada kullanıcıyı parolasız bırakır.
- **Kiracıya sızıntı = P0.** Kiracı/şube sınırını delen her bulgu özellik işinden önce gelir.

## İş bitiminde öğrenme turu

Her story/bugfix/araştırma bitiminde, "bitti" demeden önce şunu sor:
**bu işte kodu okuyarak öğrenilemeyecek ne öğrendim?** Cevap varsa kaydet:

- **Mimari karar** (yaklaşım seçildi, alternatif reddedildi, tuzak yüzünden yön
  değişti) → [ADR.md](ADR.md), sonra codebase-memory ADR aynasına yansıt.
- **Framework tuzağı / canlıda doğrulanmış sürpriz davranış** → yukarıdaki listeye
  ve `project` tipi memory'ye.
- **Çalışma tarzına dair kural** → bu dosyaya ve `feedback` tipi memory'ye.
- **Sadece koddan okunabilen şey** (sınıf yapısı, hangi dosyada ne var, geçmiş
  fix'ler) → hiçbir yere; repo ve git zaten söylüyor.

Öğrenilen bir şey yoksa zorlama, uydurma kayıt açma.
Not: `index_repository` codebase-memory ADR'sini silebilir — reindex öncesi `get`,
sonrasında `update` ile geri yaz. Kanonik kaynak her hâlükârda `ADR.md`.
