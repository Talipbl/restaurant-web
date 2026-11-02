# Testing

## The contract
- Every acceptance criterion maps to **proof**: a new test only where "Ne zaman test yazılır" says
  so; otherwise an existing test or a reproducible observation (criterion ↔ proof map in the plan).
- Tests assert **behavior**, not implementation details or mere status codes.
- `scripts/check` testleri ÇALIŞTIRMAZ; yalnız bulut ve kutu uygulamalarını temizleyip derler
  (`docs/decisions/0005`). "`scripts/check` yeşil" tek başına test kanıtı değildir.
- **Tam koşu ve proje koşusu yapılmaz.** Yalnız değiştirilen mantığı sınayan test sınıfları
  çalıştırılır: `./scripts/test <proje> "<filtre>"` (proje adları `scripts/test.conf`'ta). Betik
  filtresiz çağrıyı reddeder.
- **Kırmızı test hiçbir kapıda otomatik yakalanmaz.** CI otomatik çalışmaz (`docs/decisions/0007`).
- **Testin gösteremediği kriter, tekrarlanabilir gözlemle kanıtlanır** (komut + çıktı); "build yeşil ve
  kodu okudum" kanıt değildir. Hangi durumların testte görünmediği aşağıda listelidir.

## Hangi testler çalışır
Yalnız **ilgili bağlamdaki** test sınıfları çalışır:
- bu işte yazılan ya da değiştirilen test sınıfları,
- değiştirilen üretim sınıfını doğrudan sınayan mevcut test sınıfları (örnek: `OrderManager.cs`
  değiştiyse `OrderManager_Tests`).

| Ne zaman | Ne çalışır |
|---|---|
| Geliştirmede her plan adımından sonra | o adımın ilgili test sınıfları |
| Doğrulama aşamasında | bu işin ilgili test sınıflarının tamamı, bir kez |
| Doğrulama açığı düzeltildikten sonra | o açığın test sınıfları |

Komut: `./scripts/test <proje> "FullyQualifiedName~<TestSınıfı>|FullyQualifiedName~<Diğeri>"`.

- **Test projesini derle, çalıştırma:** test projeleri `scripts/check`'te derlenmez. Bir AppService
  ya da domain servis arayüzüne üye eklendiğinde veya değiştiğinde, `*TestsModule` ya da test tabanı
  sınıfı değiştiğinde, o arayüzü kullanan test projeleri `dotnet build <Proje>.Tests.csproj` ile
  derlenir. Başka modülün `Fake*` double'ının kırıldığını bu derleme gösterir (`docs/pitfalls.md`).
- Yalnız belge, yorum ya da spec/plan dosyası değişen işte test çalışmaz; `scripts/check` yeter.
- Kırmızı test bir sonraki adıma geçişi durdurur (`prompts/recovery/red-test.md`).
- Kanıt tablosunda her test için filtre komutu ve geçen/toplam sayısı yazılır.

## Ne zaman test yazılır
Test metodu yalnız gerçekten gerekliyse yazılır. Varsayılan: **bir kabul kriteri için en fazla bir
test metodu**, o da mevcut bir test kriteri kanıtlamıyorsa.

Test yazılır:
- Hesap, dallanma ya da durum geçişi içeren bir iş kuralı eklendiğinde ya da değiştiğinde.
- Kiracı/şube izolasyonu: global filtrenin kapsam vermediği entity'de negatif izolasyon testi (P0).
- Bir hata düzeltildiğinde: hatayı gösteren tek test (`workflows/bug-fix.md`).
- Entity kopyalama/replikasyon yeni bir entity'ye uygulandığında: `private set`'li bir değerle tek
  round-trip testi.
- Yeni HTTP ucu: mevcut route sözleşme testine (`*RouteContract_Tests`, kutu için
  `BranchBoxRouteContract_Tests`) satır eklenir; yeni test metodu açılmaz.

Test yazılmaz:
- Özellik, kurucu, DTO, sabit, lokalizasyon metni, log satırı ve DI kaydı için.
- Mapster'ın convention ile yaptığı eşleme için; yalnız özel eşleme yapılandırması varsa o
  eşleme bir kez çalıştırılarak sınanır.
- Aynı kuralın her veri kombinasyonu için ayrı metot: kombinasyonlar tek `[Theory]` içinde
  `[InlineData]` satırıdır.
- Kriteri zaten kanıtlayan bir test varsa: kanıt tablosunda o test gösterilir.
- Testin gösteremediği durumlar için (aşağıdaki liste): kanıt gözlemdir.

Yeni test, mevcut test sınıfına eklenir; yeni test sınıfı yalnız sınanan üretim sınıfının test
sınıfı yoksa açılır.

## Frameworks & layout
- xUnit + ABP integration test altyapısı; doğrulama Shouldly, sahte nesneler NSubstitute.
- Her modülün ve her uygulamanın yanında kendi `*.Tests` projesi vardır (11 proje). Domain
  testlerinin ağırlığı `*.Tests/DomainServices` altındadır; iş kuralı `*Manager`'da test edilir.
- `*.Tests` projeleri Debug'da solution build'ine **dahil değildir**: `dotnet build Restaurant.Web.slnx`
  yeşilken bir test projesi derlenmiyor olabilir. Çalıştırma yalnız filtreyle: `./scripts/test <ad> "<filtre>"`.
  Test projeleri `scripts/check`'in derlediği iki uygulamanın bağımlılığı olmadığı için orada derlenmez:
  bir arayüze üye eklemek başka modülün `Fake*` double'ını sessizce kırabilir (`docs/pitfalls.md`).
- Test host'u SQLite kullanır ve iş birimi transaction'larını kapatır (`AddAlwaysDisableUnitOfWorkTransaction`).

## Test method naming
> Kapsam: yeni yazılan ve adı değiştirilen test metotları. Mevcut testler yalnız bu kural için
> yeniden adlandırılmaz.
- **TA1 — Ad İngilizcedir ve `Should_` ile başlar.** Örnek: `Should_Reject_Sale_When_Branch_Is_Closed`.
- **TA2 — Ad, testin ulaşması gereken sonucu anlatır.** Beklenen davranış ve gerekiyorsa koşulu
  (`_When_…`) söylenir; çağrılan metodun adı ya da `Test1`, `Works`, `Case2` gibi içeriksiz adlar
  kullanılmaz.
- **TA3 — Gerekirse tek satır açıklayıcı yorum.** Ad tek başına yetmiyorsa metodun üstüne tek
  satırlık bir yorum eklenebilir; yorum Türkçedir ve "Kod yorumları" kurallarına
  (`docs/conventions.md`, KY1–KY6) uyar. Adın söylediğini tekrar eden yorum yazılmaz.

## Testlerin göstermediği durumlar (kanıt: tekrarlanabilir gözlem)
Test host'unun yapısı yüzünden aşağıdakiler yeşil testle kanıtlanamaz; gerçek SQL Server'da ya da
kod okumasıyla doğrulanır ve gözlem (komut + çıktı) kanıt olarak yazılır. Ayrıntı: `docs/pitfalls.md`.
- Yabancı anahtar ihlalleri (SQLite zorlamaz).
- İstisna yolunda geri alınan yazımlar ve transaction sınırları (test host'u transaction'ı kapatır).
- Migration betiğinin tek batch olarak çalışması (`dotnet ef migrations script` çıktısı okunur ve denenir).
- Kutu ile bulutun farklı kod sürümünde olduğu durumlar (eski kutudan gelen olay şeması).
- Kurulum betikleri (Windows PowerShell 5.1) ve temiz makine davranışı.

## Bug fix
Düzeltmeden önce hata fiilen üretilir (`workflows/bug-fix.md`): mümkünse kırmızı test, test
gösteremiyorsa kaydedilmiş canlı yeniden üretim. Düzeltmeden sonra aynı senaryonun geçtiği gösterilir.

## Protected-tests rule
Weakening asserts, deleting, or skipping tests to reach green is forbidden. A red test triggers
`prompts/recovery/red-test.md` (R-02) — first decide what is wrong: code, test, or spec.

## Characterization tests
Before refactoring untested code (`workflows/refactor.md`) and for brownfield change requests
(`workflows/change-request.md`, Preserved behavior), pin the current behavior first — warts
included — with the fewest tests that cover the code being changed; a reproducible observation is
enough where it proves the behavior.

## Evidence for UI criteria
Bu depoda arayüz yalnız `/Account/*` Razor sayfalarıdır; React arayüzü `restaurant-web-ui`
deposundadır ve kriterleri orada doğrulanır. Geliştirme doğrulaması için tarayıcı açılmaz; bir
kriter gerçekten ekran kanıtı istiyorsa önce sorulur, kanıt ekran görüntüsüdür (değişiklik
taleplerinde önce/sonra).

## Determinism
Flaky tests are fixed, not retried or skipped — see R-03. Evidence of a fix: 5 consecutive green runs.
