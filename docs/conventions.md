# Conventions

> Yalnız gerçek kurallar: buradaki her kural ya araçla zorlanır ya incelemede kontrol edilir.
> Koddan doğrudan okunamayan framework ve saha sürprizleri **[pitfalls.md](pitfalls.md)**'dedir —
> ilgili alana dokunmadan önce o bölümü oku.

## Language
- Chat language (interviews, sessions): Türkçe — ilk mesajdan itibaren, araç anlatımları ve özetler dâhil.
- Document language (docs/, specs, plans, ADRs, review and verify reports): Türkçe.
- Always English (protocol, not prose): ANEW core files, template headings and field labels,
  `Status:` values (Draft / Approved / In progress / Shipped), `Approved by / on:`, `Source:`.
- Code identifiers, branch names, commit messages: kod ve sembol adları mevcut konvansiyonu izler
  (İngilizce); yeni kod yorumları ve commit mesajları Türkçe; dal adı Jira anahtarıdır (`docs/git.md`).

## Language & framework versions
- .NET 10 (`net10.0`), ABP Framework 10 ("Application (Single Layer)" şablonundan büyüdü), EF Core + SQL Server.
- Kimlik: OpenIddict + çerez tabanlı same-origin oturum. Eşleme: Mapster. Test: xUnit, Shouldly, NSubstitute.
- Paket sürümleri projelerde elle pinlidir ve hizasızdır (`Volo.Abp.*` 10.0.2 / 10.0.3);
  `common.props` merkezîleştirmez. Yeni proje referansında NU1605 çıkarsa çağıran projedeki pin yükseltilir.

## Naming
- Modül klasörü ve proje **tekil**: `restaurant.<tekil>`, `Restaurant.<Tekil>.<Katman>`.
- Namespace, modülün kök adı bir entity adıyla çakışıyorsa **çoğul** (`Restaurant.Devices`,
  `Restaurant.Products`, `Restaurant.Recipes`), yoksa tekil (`Restaurant.Order`, `Restaurant.Shared`).
- İş kuralı sınıfı `*Manager`; bulut dilimindeki controller `*AdminController` (yetki seviyesi değil, yüzey işareti).
- Kutuya açılan uçlar `*.BranchBox.HttpApi` projesinde; host uçları `api/host/...` öneki altında.
- Yeni migration adı iş anahtarıyla başlar (`REST331_BranchBoxRollout`).

## Error handling
- İş hataları ilgili modülün `*ErrorCodes` sabitleriyle üretilir; ham metin fırlatılmaz.
- Kullanıcıya görünen her metin `tr/en/ru` üçlüsüne aynı değişiklikte eklenir.
- Sırlar (PIN, credential, bağlantı parolası) hata mesajına, loga ve denetim kaydına girmez.

## Data rules
- **Ayar mı entity mi:** davranış değiştiren, kiracı bazında açılıp kapanan şey ABP **Setting**;
  kiracıya ait olgusal veri **entity**. Referans: onboarding (REST-266).
- **Davranış değiştiren yenilik varsayılan kapalı** gelir: önce idempotent backfill, sonra bayrak.
  Güvenlik/izolasyon zorlamalarında "güvenlik varsayılan açık" ilkesi önceliklidir.
- **Backfill seed değildir:** `IDataSeedContributor` değil, `--migrate-database` akışında bir kez çalışır.
- Migration ve veri dönüşümleri idempotenttir. Tek şema: `Restaurant.Persistence`.
- Normalizasyon uygulamada `ToUpperInvariant()` ile yapılır, SQL `UPPER()` ile değil.

## Coding rules
- **Mapping'de boilerplate yok:** bire bir eşlemede tanım yazılmaz (Mapster convention); yalnız
  hesaplanmış/farklı adlı alanlar tek `IRegister`'da. Kaynağı olmayan alana `Ignore` yazılmaz.
  Çağrı yerinde `ObjectMapper.Map<TSource, TDestination>()`; `.Adapt<>()` kullanılmaz.
- **HTTP controller elle yazılır** ve assembly'si MVC uygulama parçası olmalıdır
  (`AddApplicationPartIfNotExists`), yoksa yol sessizce 404 döner.
- **Shared'ın controller'ı iki projeye ayrılır:** kutuda görünmesi gereken uç
  `Restaurant.Shared.BranchBox.HttpApi`'ye; oraya eklemek ucu şube LAN'ına açmaktır — bilinçli karar olsun.
- **Framework'ü yeniden yazma:** ABP'de hazır çözüm var mı diye önce bak.

## Agent working style
- Kullanıcının önerisini otomatik kabul etme; kodu ve mimariyi incele, daha güvenli ya da sade
  seçenek varsa gerekçesiyle öner (AGENTS.md öneri kuralı).
- Uzun `dotnet build`/`test` çıktısını hata ve özet satırlarına indir; dosyayı düzenleme aracıyla
  değiştir, betikle baştan yazma; Jira'dan yalnız gereken alanları çek.
- MSBuild özelliği geçen komutta (`/p:Version=…`) Git Bash yolu bozar (MSB1008): PowerShell kullan
  ya da `-p:` biçimini yaz.
- Geliştirme doğrulaması için tarayıcı açma; belirsizse sor.

## Öğrenme turu (iş bitiminde)
"Bitti" demeden önce sor: **bu işte kodu okuyarak öğrenilemeyecek ne öğrendim?** Spec'in
Definition of Done maddesidir.
- Mimari karar → `docs/decisions/` altında yeni ADR (`prompts/adr.md`); codebase-memory ADR aynası
  varsa ona yansıt (`index_repository` aynayı silebilir: önce `get`, sonra `update`).
- Framework tuzağı / canlıda doğrulanmış sürpriz → `docs/pitfalls.md`.
- Çalışma tarzı kuralı → bu dosya ya da ilgili `docs/` dosyası.
- Yalnız koddan okunabilen şey → hiçbir yere. Öğrenilen yoksa zorlama; "yeni bir şey yok" de.

## Enforced by tooling
- `scripts/check`: tek doğrulama komutu; adımları `scripts/check.conf`'tadır. Yalnız derlemeyi doğrular
  (bulut ve kutu uygulamaları: clean, restore, build); testleri çalıştırmaz (`docs/decisions/0005`).
- `scripts/test`: bütün test projeleri; adımları `scripts/test.conf`'ta.
- CI otomatik çalışmaz (`docs/decisions/0007`): `check.yml` ve `tests.yml` yalnız elle tetiklenir.
  Bu üç komut yerelde çalıştırılır; hiçbirini zorlayan bir kapı yoktur.
- Mimari testler: `BranchBoxRouteContract_Tests` (kutunun fiilî route tablosu),
  `CloudManagementRouteContract_Tests` (modül başına bulut yüzeyi), `BootstrapSectionRegistry_Tests`
  (başlangıç paketi kapsamı).
- `scripts/doctor --strict`: spec/plan kapıları (PR açmadan önce yerelde).
