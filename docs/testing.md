# Testing

## The contract
- Every acceptance criterion maps to at least one test (criterion ↔ test map lives in the plan).
- Tests assert **behavior**, not implementation details or mere status codes.
- `scripts/check` testleri ÇALIŞTIRMAZ; yalnız bulut ve kutu uygulamalarını temizleyip derler
  (`docs/decisions/0005`). Bu yüzden "`scripts/check` yeşil" tek başına test kanıtı değildir: bir işte
  dokunulan modülün test projesi ve kriter ↔ test eşlemesindeki testler ayrıca çalıştırılır ve çıktısı
  gösterilir.
- Testlerin komutu `scripts/test`'tir: `./scripts/test` hepsini (~10 dk), `./scripts/test <ad>` tek
  projeyi çalıştırır (adlar `scripts/test.conf`'ta: `shared`, `order`, `sync`, …).
- **Kırmızı test birleştirmeden önce hiçbir kapıda otomatik yakalanmaz.** CI'da `tests.yml` tam koşuyu
  yalnız `development`'a birleştirmeden sonra ve elle tetiklenince çalıştırır; PR'ı bloklamaz. Sevkten
  önce ilgili test projelerini çalıştırmak, işi yapanın ve doğrulayanın (QA) sorumluluğudur.
- **Testin gösteremediği kriter, tekrarlanabilir gözlemle kanıtlanır** (komut + çıktı); "build yeşil ve
  kodu okudum" kanıt değildir. Hangi durumların testte görünmediği aşağıda listelidir.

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
- Kutu ile bulutun farklı kod sürümünde olduğu replay karşılaştırmaları.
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
