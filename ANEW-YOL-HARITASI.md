# ANEW Aktarım Yol Haritası

ANEW (AI Native Engineering Workspace) şablonunun bu projeye aşamalı aktarımının planı ve güncel
durumu. Kaynak şablon: `../ai-native-engineering-workspace`. Çalışma dalı: `anew-aktarim`
(`REST-332`'nin ucundan açıldı; bu süreç için Jira kaydı açılmaz).

Bu dosya geçicidir: Faz 7 bittiğinde içeriği `docs/decisions/0004` kaydına özetlenir ve dosya silinir.

## Neden aşamalı?

Bu proje boş bir depo değil; kuralları ve kararları olgun. Şablon olduğu gibi kopyalanırsa mevcut
kuralların bir kısmını ezer. Aktarım, aşağıdaki çakışmaları önce çözecek şekilde sıralıdır.

| # | Çakışma | Sonuç | Çözüldüğü faz |
|---|---|---|---|
| 1 | `.gitignore` satır 274: `docs` | Şablonun `docs/` klasörü sessizce yok sayılır; temiz klonda `doctor` kırılır | Faz 2 |
| 2 | `scripts/init claude-code` dosyaları `cp` ile yazar | `CLAUDE.md` ve `.github/copilot-instructions.md` sormadan ezilir | Faz 1, Faz 5 |
| 3 | Şablonda `AGENTS.md` en çok 40 satır, `CLAUDE.md` yalnız işaretçi | 462 satırlık `CLAUDE.md` içeriği `docs/` altına dağıtılmalı | Faz 3 |
| 4 | "Otomatik commit atma" kuralı | Şablonun build adımı plan adımı başına commit bekler | Faz 3 (karar 5) |
| 5 | Jira anahtarlı dal adı | Şablon `feature/<spec-no>-<ad>` ister | Faz 3 (karar 4) |
| 6 | Tek `ADR.md` | Şablon `docs/decisions/NNNN-*.md` ve "kabulden sonra düzenlenmez" kuralı getirir | Faz 3 (karar 3) |
| 7 | Yeşil taban | "Bitti" demek `scripts/check` yeşil demek; test projeleri solution Debug build'ine dahil değil | Faz 4 |
| 8 | `developer-docs.yml` eskimiş | `main` dalını dinliyor, var olmayan `Restaurant.Web/WebModule.cs` yoluna bakıyor, `docs/**` değişince tetikleniyor | Faz 4 |
| 9 | `protect-shipped.sh` yolu `specs/done/` kalıbıyla eşler | Windows'ta ters eğik çizgili yolda büyük olasılıkla eşleşmez (koddan çıkarım, denenmedi) | Faz 1 |

## Onaylı kararlar (2026-10-01, Talip)

| # | Konu | Karar |
|---|---|---|
| 1 | Mod | `lite` |
| 2 | Dil | Sohbet Türkçe, dokümanlar Türkçe; protokol alanları (`Status:`, `Approved by / on:`, `Source:`, şablon başlıkları) İngilizce kalır |
| 3 | ADR | `ADR.md` tarihsel taban olarak yerinde kalır, bölünmez. Şablonun 0001–0003 kayıtları süreç kararı olarak kalır; yeni kararlar `docs/decisions/0004`'ten başlar ve 0004 bu geçişi kaydeder |
| 4 | Dal ve spec adı | Dal adı Jira anahtarıdır (`REST-xx`). Spec içinde dal adı geçmez; spec dosyası `NNNN-<ad>.md` |
| 5 | Commit | Şablonun varsayılanı: ajan plan adımı başına Conventional Commit atar. Mevcut "otomatik commit atma" kuralı Faz 3'te bununla değiştirilir |
| 6 | Tuzak listesi | `docs/pitfalls.md`'ye alana göre gruplu taşınır; `AGENTS.md`'de "ilgili bölümü dokunmadan önce oku" işaretçisi |
| 7 | Kırmızı testler | Faz 4'te düzeltilir; CI kapısı ondan sonra zorunlu olur. Test kapatılmaz |
| 8 | Birleştirme yöntemi | Merge commit kalır (şablonun squash-merge varsayılanı uygulanmaz); plan adımı başına atılan commit'ler geçmişte okunur kalır |
| 9 | Mini-spec `Source:` alanı | İş kaydı olarak kalır ve Jira anahtarını taşır. Karar 4 dosya adı ve spec gövdesi için geçerlidir |
| 10 | Geçiş dönemi | Faz 3 bitene kadar mevcut `CLAUDE.md` kuralları geçerlidir; karar 5 o zamana kadar uygulanmaz |
| 11 | Bu sürecin dalı | `anew-aktarim`; Jira kaydı açılmaz. Dal adı = Jira anahtarı kuralı ürün işleri için aynen geçerlidir |

## Değişen davranışlar

| Bugün | Aktarımdan sonra |
|---|---|
| Jira işi açılır, doğrudan koda geçilir | Önce `specs/active/` altında spec ve kabul kriterleri yazılır; spec yoksa kod yok |
| Plan sohbette konuşulur | Plan dosyaya yazılır; `Approved by / on` satırı dolmadan build başlamaz |
| "Test yaz; pratik değilse build ve kod incelemesi" | Her kabul kriteri bir teste ya da tekrarlanabilir gözleme bağlanır |
| İnceleme aynı oturumda ya da hiç | İnceleme ayrı oturumda ya da salt okunur alt ajanla yapılır; bulguları insan ayıklar |
| Test projeleri elle, tek tek çalıştırılır | Tek komut: insan, ajan ve CI aynı `scripts/check`'i çalıştırır |
| Yalnız açıkça istenince commit | Ajan plan adımı başına commit atar (karar 5) |
| Kurallar üç dosyada kopya | Tek kaynak `AGENTS.md` ve `docs/`; diğerleri işaretçi |
| CI yalnız doküman build'i | CI spec/plan kapılarını ve `check`'i zorlar |

Mevcut kurallardan yeniden yazılacak üç yer:

- **Doğrulama kuralı:** "pratik değilse build ve kod incelemesi yeter" esnekliği kalkar. Testin
  gösteremediği durumlar (SQLite'ın FK zorlamaması, kapalı transaction) için "tekrarlanabilir gözlem"
  kanıt sayılır.
- **Öğrenme turu:** spec'in "Definition of Done" maddesine ve sevk adımına bağlanır.
- **`ADR.md` başlığı:** "tek kanonik kayıt" tanımı, yeni kararların `docs/decisions/` altına
  yazılacağını söyleyecek şekilde güncellenir.

## Fazlar

### Faz 0 — Hazırlık (kod değişmez)

1. Çalışma dalı açılır: `anew-aktarim`.
2. Taban ölçülür: solution build'i ve 11 test projesinin süresi ile kırmızı test listesi.
3. Kararlar onaylanır.

Çıkış: karar listesi onaylı, taban raporu elde.

### Faz 1 — Şablonu aktarıma hazırlama (şablon reposunda)

1. `protect-shipped.sh` Windows yollarıyla çalışır hale getirilir ve denenir.
2. `scripts/init`'e var olan dosyayı ezmeme koruması eklenir.
3. `scripts/doctor` zorunlu listesine `workflows/change-request.md` eklenir.

Çıkış: şablonda `doctor` yeşil, hook Windows'ta denenmiş.

### Faz 2 — Çekirdeği kopyalama (tek commit, davranış değişmez)

1. `.gitignore`'daki `docs` satırı daraltılır.
2. `docs/`, `specs/`, `workflows/`, `prompts/`, `scripts/` ve `.github/pull_request_template.md` kopyalanır.
3. Şablonun `README.md`, `LICENSE`, `CHANGELOG.md`, `AGENTS.md` ve `CLAUDE.md` dosyaları kopyalanmaz.
4. `.gitattributes`'a betikler için LF satırları eklenir; betiklerin çalıştırma biti korunur.

Çıkış: `git check-ignore` temiz, `scripts/doctor` yapı kontrolünü geçiyor.

### Faz 3 — Bootstrap (içerik taşıma ve kural güncelleme)

Mülakat sıfırdan sorulmaz; mevcut dosyalardan çıkarılıp onaylatılır.

| Kaynak | Hedef |
|---|---|
| `ADR.md` mimari, sınırlar, felsefe | `docs/architecture.md` özet ve işaretçi; `ADR.md` yerinde kalır |
| `KUTU-REHBERI.md` §1 sözlük, iş kuralları | `docs/domain.md` (işaretçi, kopya değil) |
| `CLAUDE.md` kodlama konvansiyonları, dil | `docs/conventions.md` |
| `CLAUDE.md` doğrulama, test tuzakları | `docs/testing.md` |
| Git kuralları (stash yasağı, Jira dalı, commit) | `docs/git.md` |
| İzolasyon P0, sır kuralları, kutu yüzeyi | `docs/security.md` |
| Tuzak listesi | `docs/pitfalls.md`, alana göre gruplu |
| `AGENTS.md`, `CLAUDE.md`, `copilot-instructions.md` | 40 satırlık tek `AGENTS.md` ve iki işaretçi |
| Geçiş kararı | `docs/decisions/0004-anew-gecisi.md` |

Çıkış: temiz bir oturumda bağlam sınavı ("`ICurrentOrganizationUnit` neden Singleton?") yalnız
dosyalardan doğru yanıtlanıyor; `scripts/doctor` yapılandırma uyarısı vermiyor.

### Faz 4 — Doğrulama sözleşmesi

1. `scripts/check.conf` yazılır: build, 11 test projesi tek tek, `git diff --check`. Git Bash'te
   `/p:` yerine `-p:` kullanılır.
2. Kırmızı testler çözülür; test kapatılmaz.
3. `.github/workflows/check.yml` eklenir; `developer-docs.yml` düzeltilir ya da kaldırılır. Runner
   işletim sistemi taban ölçümüne göre seçilir (kutu projeleri `win-x64`).

Çıkış: `scripts/check` yerelde ve CI'da yeşil.

### Faz 5 — Adapter

1. Faz 3 bittikten sonra `scripts/init claude-code` çalıştırılır.
2. `.claude/settings.json` yasak listesine `git stash` eklenir.
3. Codex şablonun generic yolunu kullanır; `AGENTS.md`'yi kendisi okur.

Çıkış: `/analyze` çalışıyor, `specs/done/` altına yazma engelleniyor.

### Faz 6 — Pilot

Küçük, gerçek bir REST işi uçtan uca yürütülür; spec'teki skor kartı doldurulur ve sürtünen kurallar
ayarlanır.

### Faz 7 — Kalıcılaştırma

1. `doctor --strict` ve `check` PR'da zorunlu olur.
2. Eski kural kopyaları ve bu dosya silinir.
3. `restaurant-web-ui` için ayrı bir aktarım planlanır.

## Durum

| Faz | Durum |
|---|---|
| 0 | Tamamlandı (2026-10-01) — taban raporu aşağıda |
| 1 | Düzeltmeler hazır ve sınandı (2026-10-01); şablon reposunun `fix/brownfield-adoption` dalında commit edilmemiş duruyor — commit kararı Talip'te |
| 2 | Tamamlandı (2026-10-01, commit `fdf379c`) — ayrıntı aşağıda |
| 3 | Tamamlandı (2026-10-01, commit `a8e5902`); bağlam sınavı geçti — ayrıntı aşağıda |
| 4 | Büyük ölçüde tamam (2026-10-01): `check.conf` ve `check.yml` eklendi, 16 kırmızı test çözüldü, `scripts/check` yeşil (13 adım, 570 sn). **Sonradan daraltıldı (Talip, 2026-10-01):** `scripts/check` artık yalnız bulut ve kutu uygulamalarını clean/restore/build eder (6 adım, ~45 sn); testler sözleşmenin dışında ve hiçbir kapıda otomatik çalışmıyor (`docs/testing.md`). Kalan: CI'da ilk yeşil koşu |
| 5 | Kurulum yapıldı (2026-10-01): `adapters/` kopyalandı, `scripts/init claude-code` çakışmasız kuruldu, yasak listesine `git stash` eklendi, hook elle sınandı. Kalan: gerçek bir Claude Code oturumunda `/analyze` ve hook denemesi |
| 6 | Sürüyor (2026-10-01): pilot iş davet linki kotası (REST-332, dal `REST-332`; `anew-aktarim` PR #37 ile bu dala birleşti). Spec `specs/active/0001-davet-linki-kotasi.md` `In progress`; plan onaylandı (Talip, 2026-10-01); build, bağımsız inceleme, ayıklama ve doğrulama (VERIFY) tamamlandı; `scripts/check` yeşil. PR açıldı. Bekleyen kapı: sevk (Talip) — canlıya almadan önce `App:KnownProxies` gözlemi (spec "Ship condition"); birleştirince spec `specs/done/` altına taşınır ve skor kartı doldurulur. Ayrı iş kayıtları: REST-333, REST-334, REST-335, REST-336, REST-337 |
| 7 | Sürüyor (2026-10-01) — ayrıntı aşağıda |

### Faz 7 durumu (2026-10-01)

Yapılanlar:

- `scripts/check` derlemeye daraltıldı, testler `scripts/test`'e ayrıldı, CI'da `tests.yml` eklendi
  (karar: `docs/decisions/0005-check-yalniz-derleme.md`).
- Entegrasyon dalı `development` olarak düzeltildi (`docs/git.md`, `check.yml`).
- Eski kural kopyaları: `CLAUDE.md` ve `.github/copilot-instructions.md` işaretçi; eski 119 satırlık
  `AGENTS.md` yerini 40 satırlık yön levhasına bıraktı. Depoda kural kopyası kalmadı.
- `ADR.md`'de bağlam sınavının bulduğu üç bayat olgu düzeltildi (başlık damgası, STACK "Docs" satırı,
  dil kuralı notu).

Kalanlar (hepsi Talip'in adımı ya da kararı):

| # | İş | Not |
|---|---|---|
| 1 | PR'ı (`REST-332` → `development`) birleştirmek | CI ilk kez çalışacak: `check.yml` (doctor + derleme). Kırılırsa nedeni büyük olasılıkla ortam farkı |
| 2 | Sevk koşulu gözlemi (`App:KnownProxies`) | Spec 0001 "Ship condition"; canlıya almadan önce |
| 3 | Birleştirince spec'i `specs/done/` altına taşımak, `Status: Shipped`, skor kartı | Önerilen değerler: spec revizyonu 1, düzeltme turu 1, bulgular 5 gerçek / 1 gürültü, regresyon 0 |
| 4 | GitHub'da dal koruması: `development` için `doctor` ve `check` zorunlu durum denetimi | Depo ayarı; ajan yapamaz. Varsayılan dalı `development` yapmak da değerlendirilmeli (`master` ilk commit'te duruyor) |
| 5 | Bu dosyanın silinmesi | 1–4 bitince; kapanış özeti `docs/decisions/` altına yeni bir kayıt olarak yazılır (0004 kabul edildiği için düzenlenmez) |
| 6 | `restaurant-web-ui` için ayrı aktarım | Ayrı karar; bu deponun `docs/` içeriği oraya kopyalanmaz, şablondan yeniden bootstrap edilir |
| 7 | Şablon reposundaki Faz 1 düzeltmeleri | `ai-native-engineering-workspace`, dal `fix/brownfield-adoption`, commit edilmemiş; commit kararı Talip'te |

Bilinen açık işler Jira'da: REST-333 (API kota önekleri), REST-334 (KnownProxies), REST-335 (429 gövdesi),
REST-336 (kota sözleşme testi), REST-337 (paket güvenlik açıkları).

### Bağımsız inceleme (2026-10-01, salt okunur alt ajan, test düzeltme paketi)

Hüküm: iki kod düzeltmesi doğru ve asgari; hiçbir assert zayıflatılmadı; silmeler güvenli. Triage:

| Bulgu | Karar |
|---|---|
| Davet sayfası `/onboarding/{token}` yolunda, davet kotası (`WebModule` rate limiter) `/app/onboarding` önekine bakıyor; token deneme ucunda kota uygulanmıyor olabilir | **investigate** — kapsam dışı, ayrı iş (R-05: önce yeniden üretim) |
| Onboarding testindeki yorum `/onboarding`'i "eski yol" diye anıyordu | real — yorum düzeltildi |
| `SessionLockAuditLogAppService` aynı "Ad Soyad" kusurunu taşıyor | real — kırmızı test yazıldı, düzeltildi |
| Recipe ve Shared'da sahipsiz `ISampleAppService`/`SampleDto` | real — silindi |
| Ürün listesi kararı yalnız test yorumunda yazılı | real — `docs/domain.md` BR-11 |
| İş günü ve gün sonu raporunda "Ad Soyad" dalı / ad çözümü assert'i yok | açık — ayrı küçük iş önerisi |

### Faz 4 ara raporu (2026-10-01)

- `scripts/check.conf` yazıldı: `git diff --check`, solution build'i, 11 test projesi (hızlılar önce).
  `./scripts/check` çalışıyor ve beklendiği gibi ilk kırmızı adımda duruyor (`test-recipe`, 98 sn).
  `scripts/doctor`: 0 FAIL, 0 WARN.
- `.github/workflows/check.yml` taslağı: `doctor --strict` (ubuntu) ve `scripts/check` (windows, .NET 10);
  PR'da ve `development`'a push'ta çalışır. CI'da henüz denenmedi. (İlk yazımda `master` denmişti;
  fiilî entegrasyon dalı `development` olduğu için 2026-10-01'de düzeltildi.)

Kırmızı 16 testin kök nedenleri (kod okunarak; düzeltme yapılmadı):

| Grup | Test sayısı | Kök neden | Sınıf | Öneri |
|---|---|---|---|---|
| Inventory `SampleAppService_Tests` | 2 | ABP şablonunun demo testi; `ISampleAppService`'in uygulaması yok | Artık geçersiz örnek | Demo testi ve sahipsiz arayüzü sil |
| Recipe `ExampleController_Tests` | 1 | ABP şablonunun demo testi; `api/Recipe/example` controller'ı yok | Artık geçersiz örnek | Demo testi sil |
| Shared `DayEndReportAppService_Tests` | 2 | `MapToDtoAsync`: `id.HasValue \|\| id != Guid.Empty` null'ı geçiriyor, `.Value` patlıyor (rapor hiç yeniden üretilmemişse) | **Kod hatası** | `&&` ile düzelt; mevcut testler yeniden üretim testi olur |
| Shared `BusinessDayAppService_Tests` | 2 | `OpenedByUserName` "Ad Soyad" ile dolduruluyor; ad/soyad boşsa `" "` dönüyor, test kullanıcı adını bekliyor | Kod–test çelişkisi | Ad/soyad boşsa kullanıcı adına düş (boşluk dönmek her durumda hata) |
| Shared `OnboardingEnforcementPolicy_Tests` | 3 | Politika `/app/onboarding` yolunu muaf tutuyor (ilk commit'ten beri); test `/onboarding` bekliyor | Test eskimiş | Test girdilerini `/app/onboarding` yap |
| Recipe `RecipeVersioning_Tests` | 5 | `GetVersionListAsync` REST-201'den beri canlı sürümü de listeliyor; testler yalnız kapanmış sürümleri sayıyor | Test eskimiş | Beklentileri canlı sürümü hesaba katacak şekilde güncelle |
| Product `ProductsAppService_Tests` | 1 | `GetListAsync` listeyi geçerli şubede satışa açık ürünlere süzüyor; test "şubeden bağımsız listelenir" diyor | Kod–test çelişkisi (davranış kararı) | Karar Talip'te: liste şubeye göre mi süzülmeli? |

Kararlar (2026-10-01, Talip) ve uygulama: öneriler aynen uygulandı; ürün listesinde **kod haklı**
(liste şubeye göre süzülür), test buna göre güncellendi. `developer-docs.yml` silindi. Commit kuralı
şablonun satırlarına çekildi (`docs/git.md`). Düzeltmeler `anew-aktarim` dalında kaldı.
Bilinçli olarak dokunulmayanlar: `SessionLockAuditLogAppService` aynı "Ad Soyad" kalıbını taşıyor
(kırmızı testi yok); `restaurant.recipe` ve `restaurant.shared` sözleşmelerinde sahipsiz
`ISampleAppService`/`SampleDto` duruyor.

Bağlam sınavı (Faz 3 çıkış ölçütü): temiz bir alt ajan yalnız Markdown dosyalarını okuyarak 10 sorunun
10'unu kaynak göstererek yanıtladı. Bulduğu pürüzler: `ADR.md` STACK tablosu `docs/`'u hâlâ geliştirici
portalı olarak tanımlıyor ve "Son güncelleme" damgası bayat; `docs/pitfalls.md`'de hedefi boş bir bağlantı
(kaynaktan aynen taşındı); slash komutları Faz 5'e kadar kurulu değil.

### Faz 3 raporu (2026-10-01)

| Dosya | Durum |
|---|---|
| `AGENTS.md` | 119 satırdan 40 satıra: proje özeti, `Mode: lite`, `Language: chat=tr · docs=tr`, sekiz değişmez kural (şablondan aynen), yer tablosu |
| `CLAUDE.md`, `.github/copilot-instructions.md` | Şablonun işaretçi metinleriyle değiştirildi (462 → 5 satır, 59 → 3 satır) |
| `docs/pitfalls.md` | Yeni. `CLAUDE.md`'deki 63 tuzak, 9 alan başlığı altında; betikle taşındı, 360 satırın tamamı kaynakla aynı |
| `docs/architecture.md`, `domain.md`, `conventions.md`, `testing.md`, `security.md`, `git.md` | Mevcut kurallardan ve `ADR.md`'den dolduruldu; `ADR.md` ve `KUTU-REHBERI.md`'ye işaret eder, kopyalamaz |
| `docs/decisions/0004-anew-gecisi.md` | Yeni. Geçiş kararı ve reddedilen seçenekler |
| `ADR.md` | Yalnız baştaki kural paragrafı: "2026-10-01'e kadarki kararların kaydı; yenileri `docs/decisions/`" |
| `specs/TEMPLATE.md`, `specs/TEMPLATE-mini.md` | Definition of Done'a öğrenme turu maddesi |
| `prompts/build.md` | Dal kuralı `docs/git.md`'ye (Jira anahtarı) ve `docs/pitfalls.md`'ye bağlandı |

Kural olarak değişenler (taşıma değil):

- Commit: "yalnız açıkça istenince" kalktı; plan adımı boyutunda commit, mesajı ajan yazar, insan onaylar.
- Doğrulama: "pratik değilse build ve kod incelemesi yeter" kalktı; kriter başına test ya da tekrarlanabilir gözlem.
- Öğrenme turu Definition of Done maddesi oldu; mimari karar artık `docs/decisions/`'a yazılır.
- Önemsiz değişiklik politikası (yeni): PR + bağımsız inceleme, spec yok — onay bekliyor.

`scripts/doctor`: 0 FAIL, 1 WARN (`scripts/check.conf` yok — Faz 4).

Çıkış ölçütünden kalan: temiz bir oturumda bağlam sınavı.

### Faz 2 raporu (2026-10-01)

- Şablonun çalışma ağacından (Faz 1 düzeltmeleri dahil, commit edilmemiş hali) 57 dosya kopyalandı:
  `docs/` (16), `specs/`, `workflows/`, `prompts/`, `scripts/`, `.github/pull_request_template.md`.
  Hepsi kaynakla bayt düzeyinde aynı.
- `.gitignore`: `docs` satırı kaldırıldı; yerine yalnız `/docs/node_modules/`, `/docs/.next/`,
  `/docs/out/` yok sayılıyor. `docs/` bu depoda hiç izlenmemişti ve hiçbir betik oraya yazmıyor.
- `.gitattributes`: `/scripts/* text eol=lf` eklendi. `scripts/check`, `doctor`, `init` indekste `100755`.
- `git check-ignore`: 57 dosyanın hiçbiri yok sayılmıyor.
- `scripts/doctor`: "core structure complete". Genel sonuç 1 FAIL, 3 WARN — hepsi Faz 3–4'ün işi:
  `AGENTS.md`'de değişmez kurallar bloğu yok (FAIL), `Language` satırı yok, 119 satır, `check.conf` yok.
- `doctor`'ın üç "ok" satırı bu aşamada yanıltıcı: `AGENTS.md configured`, `operating mode set` ve
  `an AI tool adapter is installed` yalnız eski dosyalar var olduğu için geçiyor.

Faz 5 öncesi karar gerektiren boşluk: `scripts/init` şablonun `adapters/` klasörünü okur; bu klasör
Faz 2 kapsamında kopyalanmadı. Öneri: Faz 5'in başında `adapters/` de kopyalansın.

### Faz 0 taban raporu (2026-10-01, `anew-aktarim` @ `9564639`)

- **Dal:** `anew-aktarim`, `REST-332`'nin ucundan açıldı; çalışma ağacı temizdi.
- **Build:** `dotnet build Restaurant.Web.slnx` yeşil — 0 hata, 599 uyarı, 60 sn.
- **Testler:** 11 proje, 2264 test — 2247 geçti, 16 başarısız, 1 atlandı. Toplam süre 593 sn
  (yaklaşık 10 dk; her projenin kendi derlemesi dahil, sırayla çalıştırıldı).

| Proje | Toplam | Başarısız | Süre (sn) |
|---|---|---|---|
| `Restaurant.BranchBox.Bootstrapper.Tests` | 1 | 0 | 7 |
| `Restaurant.BranchBox.Tests` | 214 | 0 | 109 |
| `Restaurant.BranchBox.UpdateAgent.Tests` | 37 | 0 | 7 |
| `Restaurant.BranchBox.Updater.Tests` | 51 | 0 | 17 |
| `Restaurant.Device.Tests` | 263 | 0 | 58 |
| `Restaurant.Inventory.Tests` | 343 | 2 | 54 |
| `Restaurant.Order.Tests` | 253 | 0 | 49 |
| `Restaurant.Product.Tests` | 297 | 1 | 51 |
| `Restaurant.Recipe.Tests` | 100 | 6 | 36 |
| `Restaurant.Shared.Tests` | 453 | 7 (1 atlandı) | 78 |
| `Restaurant.Sync.Tests` | 252 | 0 | 127 |

Başarısız 16 test (dağılım `ADR.md` "Bilinen tutarsızlıklar" bölümündeki 2026-09-04 kaydıyla aynı:
shared 7, recipe 6, inventory 2, product 1):

- **Inventory (2):** `SampleAppService_Tests.GetAsync`, `SampleAppService_Tests.GetAuthorizedAsync`
- **Product (1):** `ProductsAppService_Tests.Should_List_And_Get_Product_Regardless_Of_Current_OrganizationUnit`
- **Recipe (6):** `ExampleController_Tests.GetAsync` ve `RecipeVersioning_Tests` içinde beş test
  (`Should_Keep_Version_Ranges_Gapless_Across_Multiple_Structural_Updates`,
  `Should_Keep_Single_Active_Recipe_Row_Per_Product_Across_Multiple_Structural_Updates`,
  `Should_Create_New_Version_When_Item_Quantity_Changes`,
  `Should_Not_Create_Version_When_Only_Name_Or_Description_Changes`,
  `Should_Not_Create_Version_When_Only_DisplayOrder_Changes`)
- **Shared (7):** `DayEndReportAppService_Tests` (2: `CloseAsync_Should_Generate_A_DayEndReport_Reflecting_The_Sales_Summary`,
  `ExportAsync_Should_Return_A_NonEmpty_Turkish_Text_Report`), `OnboardingEnforcementPolicy_Tests`
  (3: `Wizard_Should_Be_Reachable` iki yol, `Matching_Should_Be_Case_Insensitive`),
  `BusinessDayAppService_Tests` (2: `GetCurrentAsync_And_GetListAsync_Should_Also_Resolve_UserNames`,
  `OpenAsync_And_CloseAsync_Should_Resolve_UserNames_For_Both_Different_Users`)

Faz 4 için çıkarımlar:

- `scripts/check` bu haliyle yaklaşık 11 dakika sürer (build 1 dk, testler 10 dk). Şablonun "tek ve
  ucuz komut" varsayımı için uzun; Faz 4'te süreyi kısaltma seçenekleri (ortak tek derleme ve
  `--no-build`, projeleri paralel çalıştırma) ölçülüp karara bağlanmalı.
- 16 kırmızı testin nedenleri henüz incelenmedi; Faz 4'ün ilk işi her birini "kod mu, test mi,
  artık geçersiz örnek test mi" diye sınıflandırmak.
- Tüm testler Windows'ta çalıştırıldı; Linux runner'da geçip geçmedikleri ölçülmedi.
