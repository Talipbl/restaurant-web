# Testing

## The contract
- Every acceptance criterion maps to at least one test (criterion ↔ test map lives in the plan).
- Tests assert **behavior**, not implementation details or mere status codes.
- `scripts/check` testleri ÇALIŞTIRMAZ; yalnız bulut ve kutu uygulamalarını temizleyip derler
  (`docs/decisions/0005`). Bu yüzden "`scripts/check` yeşil" tek başına test kanıtı değildir: testler
  aşağıdaki "Ne zaman hangi testler çalışır" bölümüne göre ayrıca çalıştırılır ve çıktısı gösterilir.
- Testlerin komutu `scripts/test`'tir: `./scripts/test` hepsini (~10 dk), `./scripts/test <ad>` tek
  projeyi çalıştırır (adlar `scripts/test.conf`'ta: `shared`, `order`, `sync`, …).
- **Kırmızı test hiçbir kapıda otomatik yakalanmaz.** CI otomatik çalışmaz (`docs/decisions/0007`):
  `check.yml` ve `tests.yml` yalnız elle tetiklenir. Derlemeyi ve testleri sevkten önce yerelde
  çalıştırıp çıktısını göstermek, işi yapanın ve doğrulayanın (QA) sorumluluğudur.
- **Testin gösteremediği kriter, tekrarlanabilir gözlemle kanıtlanır** (komut + çıktı); "build yeşil ve
  kodu okudum" kanıt değildir. Hangi durumların testte görünmediği aşağıda listelidir.

## Ne zaman hangi testler çalışır
Gerekçe: tam koşu (`./scripts/test`) yaklaşık 10 dakika sürer; bir proje 1–4 dakika. Her adımda proje
ya da tam koşu yapmak bir işi saatlerce uzatır ve modüller arası kırılmayı tek tam koşudan daha iyi
yakalamaz.

| Kademe | Ne zaman | Komut |
|---|---|---|
| T1 — Değişen testler | Geliştirmede her plan adımından sonra. İnceleme bulgusunun her düzeltmesinden sonra. | `dotnet test <proje>.csproj --filter "FullyQualifiedName~<TestSınıfı>"` (yeni ve değişen test sınıfları) |
| T2 — Dokunulan projeler | Geliştirme bitince, incelemeye vermeden önce bir kez. İnceleme düzeltme turunun sonunda bir kez. | `./scripts/test <ad>`: üretim ya da test kodu değişen her modülün test projesi |
| T3 — Tam koşu | PR açmadan önce bir kez (doğrulama aşaması). | `./scripts/test` |

- **T3 şu değişikliklerde T2'nin yerine geçer:** bir AppService ya da domain servis arayüzüne üye
  eklendiğinde ya da üye değiştiğinde (başka modülün `Fake*` double'ı kırılabilir); bir `*TestsModule`
  ya da test tabanı sınıfı değiştiğinde; `Restaurant.Shared.Domain`, `Restaurant.Shared.Core` ya da
  Sync modülünün üretim kodu değiştiğinde (bütün modüller bunlara bağlıdır).
- Yalnız belge, yorum ya da spec/plan dosyası değişen işte test koşusu yapılmaz; `scripts/check` yeter.
- T1'de kırmızı test bir sonraki adıma geçişi durdurur (`prompts/recovery/red-test.md`).
- Kanıt tablosunda her test için hangi kademede ve hangi commit'te çalıştığı yazılır.

## Frameworks & layout
- xUnit + ABP integration test altyapısı; doğrulama Shouldly, sahte nesneler NSubstitute.
- Her modülün ve her uygulamanın yanında kendi `*.Tests` projesi vardır (11 proje). Domain
  testlerinin ağırlığı `*.Tests/DomainServices` altındadır; iş kuralı `*Manager`'da test edilir.
- `*.Tests` projeleri Debug'da solution build'ine **dahil değildir**: `dotnet build Restaurant.Web.slnx`
  yeşilken bir test projesi derlenmiyor olabilir. Tek tek çalıştırma: `./scripts/test <ad>` ya da
  `dotnet test modules/<modül>/<Proje>.Tests/<Proje>.Tests.csproj` (uygulama testleri `apps/` altında).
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

## What must be tested
- Her iş kuralı (`docs/domain.md` BR-n) ve her yeni davranış: test sınıfı.
- Kiracı/şube izolasyonu: global filtrenin kapsam vermediği entity'lerde negatif izolasyon testi zorunludur.
- Yeni HTTP ucu: route/controller sözleşmesi (`*RouteContract_Tests`); kutuya açılan uç ayrıca
  `BranchBoxRouteContract_Tests`'ten geçmelidir.
- Mapster eşlemesi: build kanıt değildir (runtime'da derlenir); eşleme fiilen çalıştırılarak test edilir.
- Entity kopyalama/replikasyon: round-trip testi varsayılan olmayan, `private set`'li bir değerle yazılır.
- AppService arayüzüne üye eklendiyse diğer modüllerin `Fake*` double'ları taranır.

### Testlerin göstermediği durumlar (kanıt: tekrarlanabilir gözlem)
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
included. They are written from observation, not from what the code "should" do.

## Evidence for UI criteria
Bu depoda arayüz yalnız `/Account/*` Razor sayfalarıdır; React arayüzü `restaurant-web-ui`
deposundadır ve kriterleri orada doğrulanır. Geliştirme doğrulaması için tarayıcı açılmaz; bir
kriter gerçekten ekran kanıtı istiyorsa önce sorulur, kanıt ekran görüntüsüdür (değişiklik
taleplerinde önce/sonra).

## Determinism
Flaky tests are fixed, not retried or skipped — see R-03. Evidence of a fix: 5 consecutive green runs.
