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

## Writing rules (ASD-STE100'den uyarlanmış)

> Kapsam: spec, plan, ADR, kod yorumları ve ajanın kullanıcıyla yazışması. Saha runbook'ları
> kapsam dışıdır. Bu kurallar STE uyumluluğu iddia etmez; STE yalnız İngilizce için tanımlıdır.
> Araç zorlamaz: Analyst spec'i yazdıktan sonraki öz-eleştiride kontrol eder, insan onay noktasında
> kontrol eder; kod yorumlarını inceleme kontrol eder. Gerekçe: `docs/decisions/0008`.

### Belgeler: spec, plan, ADR

- **Y1 — Her terimin tek anlamı olur.** Terimi `docs/domain.md`'deki adıyla yazın. Yeni bir
  terimi ilk geçtiği yerde tanımlayın. Aynı kelimeyi iki ayrı şey için kullanmayın.
  - Yanlış: Bir satırda "işareti elle silme", alt satırda "işareti sil" (iki ayrı dosya).
  - Doğru: `state/update-maintenance.json` dosyasını silmeyin. / `identity/reprovision-required` dosyasını silin.
- **Y2 — Her kabul kriterinde tek koşul olur.** "ya da" ile bağlanan koşulları ayrı kriterlere bölün.
  - Yanlış: "Yer tutucu kaldığında ya da özel anahtar yolu yanlış olduğunda hazırlama durur."
  - Doğru: AC-2a yer tutucu kaldığında, AC-2b özel anahtar yolu yanlış olduğunda.
- **Y3 — Ölçülemeyen nitelik ve koşul kullanılmaz.** "gerekirse", "uygun", "hızlı", "makul",
  "yeterli", "vb." yerine bir sayı ya da somut bir koşul yazın.
  - Yanlış: "Doğrulama yerelde yapılır: `scripts/check` ve gerekirse `scripts/test`."
  - Doğru: "… `scripts/test` de çalıştırılır, şu koşulda: <somut, sınanabilir koşul>."
- **Y4 — Her eylemin nesnesi ve yeri belli olur.** Plan adımında dosyanın yolunu ya da komutu
  yazın. "Kontrol et" ve "düzelt" tek başına kullanılmaz.
  - Yanlış: "Servisi durdur, eski token'ı sil."
  - Doğru: "`Restaurant BranchBox` servisini durdurun. `identity\enrollment-token.txt` dosyasını silin."
- **Y5 — Önce öneri, sonra gerekçe.** Her soru, risk ve bulgu `Öneri:` satırıyla başlar. ADR'nin
  karar cümlesi etken çatıda yazılır ve kimin ne yaptığını söyler.

### Kod yorumları

> Kapsam: yeni ya da değiştirilen yorumlar (`//`, `///`, `#`, `<!-- -->`). Migration adı ve test
> verisindeki sabitler kapsam dışıdır. Gerekçe: bir iş kaydının bakış açısıyla yazılan yorum, kayıt
> kapanınca ya anlaşılmaz ya da yanlış olur. İş anahtarı commit mesajında ve dal adında zaten
> durur; `git blame` satırın hangi işten geldiğini bulur.

- **KY1 — Yorum kendi başına anlaşılır.** Okur Jira'yı, spec'i ya da ADR'yi açmadan cümleyi anlar.
  Kuralı, kararı ya da formülü adıyla değil içeriğiyle yazın. Spec ve plan kodu (`CB-6b`, `K2`,
  `Faz 3`, `kabul kriteri 9`) kullanmayın.
  - Yanlış: "REST-162'nin tüketim formülü devre dışı kalmalı."
  - Doğru: "Hedef stok tanımlıysa öneri yalnız hedef − mevcut stoktur; tüketime dayalı formül kullanılmaz."
- **KY2 — Yorum nedeni anlatır.** Koddan okunan şeyi tekrar yazmayın.
  - Yanlış: "Kullanıcıyı kilitle, sonra giriş yap."
  - Doğru: "Kilit girişten önce kurulur: ABP dinamik claim'leri önbelleğe alır ve kilit bu önbelleği temizlemez."
- **KY3 — Yorum bugünkü kodu anlatır, geçmişini değil.** "Eskiden", "artık", "regresyon: … yapmıyordu"
  gibi anlatım commit mesajına gider. Eski sürümle uyum anlatılacaksa koşulu bir değerle yazın.
  - Yanlış: "REST-330 öncesi kutu alanı göndermez."
  - Doğru: "Kanal raporu üretmeyen eski kutu bu alanı göndermez; değer 0 gelir."
- **KY4 — Kodun ya da projenin durumu zamana bağlı sözle anlatılmaz.** "Henüz yok", "bugün",
  "şu an", "gelene kadar" iş bitince yanlış olur; bu sözler yalnız KY5'teki biçimde yazılır. Bir
  nesnenin yaşam döngüsünü anlatan söz bu kurala girmez: "henüz aktive edilmemiş kutu" doğrudur.
  - Yanlış: "Üretim emri henüz yok; maliyet elle veriliyor."
  - Doğru: "Ara ürünün maliyeti elle veriliyor: test yalnız bu maliyetin reçeteye nasıl yansıdığını sınar."
- **KY5 — Jira anahtarı yalnız açık bir işe bağlı geçici durum için yazılır.** Biçim:
  "Geçici: <ne yapılıyor>. <anahtar> kapanınca <ne kaldırılır>." Satırın hangi işten geldiğini
  göstermek için anahtar yazılmaz.
  - Yanlış: `// bkz. REST-181` ya da "bkz. REST-325 - …" ön eki.
  - Doğru: "Geçici: kanal raporu düz alanlardan türetiliyor. REST-NNN kapanınca bu dal kaldırılır."
- **KY6 — Yorum kısadır.** İlk cümle ne yapıldığını ve nedenini en fazla 2 satırda söyler. Blok en
  fazla 8 satır metin içerir; boş satırlar ve yalnız etiket taşıyan satırlar (`<summary>`,
  `<para>`) sayılmaz. Gerekçe daha uzunsa `docs/pitfalls.md` dosyasına ya da bir ADR'ye taşıyın;
  yorum oraya dosya yoluyla tek cümlede bağlanır.

### Kullanıcıyla iletişim

Kurallar mesajın türüne göre uygulanır:

| Mesaj türü | Örnek | Kurallar |
|---|---|---|
| Karar veya onay isteği | spec onayı, plan onayı, seçenek tercihi | İ1, İ6–İ9 |
| Kullanıcıya iş verme | "VM'de şunu çalıştırın" | İ2, İ4, İ6–İ8 |
| Durum ve sonuç raporu | "bitti", test sonucu, devir notu | İ3, İ4, İ6–İ8 |
| Açıklama ve öğretme | "X nedir?", mimari anlatım | Yalnız İ4 ve İ8 |

- **İ1 — Karar isteği.** Öneriyi en başa yazın, gerekçeyi sonra. Her madde tek bir karar sorar.
  Seçenekleri numaralayın. Mesajın sonunda, onay gelirse ne olacağını tek cümleyle yazın.
- **İ2 — Kullanıcıya iş verme.** Her adım tek bir eylemdir ve şunları söyler: tam komut, nerede
  çalışacağı (makine, kabuk), beklenen sonuç ve **geri getirilecek kanıt** (log yolu, çıktı
  satırı, ekran görüntüsü). Kullanıcının "oldu" demesi kanıt değildir. Kanıt tablosunda
  "Kullanıcı beyanı" olarak ayrıca yazılır ve o kriter kanıtlanmış sayılmaz.
- **İ3 — Durum raporu.** Her iddia üç etiketten birini alır: **Doğrulandı** (kanıtıyla),
  **Doğrulanmadı**, **Varsayım**. "Büyük ölçüde", "muhtemelen çalışır", "sorun olmamalı" kullanılmaz.
- **İ4 — Terimler.** Sohbette belgedeki terimi kullanın. Dosya ve servis adlarını tam yazın:
  "servis" değil, `Restaurant BranchBox` servisi.
- **İ5 — Kullanıcının talimatı belirsizse.** Eylemin geri alınması zorsa önce tek satırla
  teyit isteyin: "Anladığım: …". Eylem kolayca geri alınabiliyorsa varsayımınızı yazın ve devam edin.
- **İ6 — Okurun görmediği metne adıyla atıf yapılmaz.** Süreç kavramını adıyla değil, ne
  yaptığıyla anlatın. Kaynak gerekiyorsa bağlantısını verin.
  - Yanlış: "Kural sırayla uygulanıyor."
  - Doğru: "Bu işi sınıflandırmak için süreçteki üç soruyu sırayla sordum (`workflows/change-request.md`)."
- **İ7 — Kod tanımlayıcısı açıklamasız kullanılmaz.** Önce davranışı iş diliyle anlatın.
  Tanımlayıcıyı ve dosya bağlantısını ondan sonra, kanıt olarak verin.
  - Yanlış: "Tüketim işleyicisi her iki tarafta `Preserve`."
  - Doğru: "Satıştan stok düşen işlem hem kutuda çalışır hem de satış buluta aktarılınca bulutta
    yeniden çalışır (`ReplayBehavior.Preserve`)."
- **İ8 — Kelime kelime çeviri yapılmaz.** İngilizce süreç terimi için aşağıdaki sözlükteki
  karşılığı kullanın. Sözlükte yoksa terimi çevirmeyin, anlamını bir Türkçe cümleyle anlatın.
  - Yanlış: "şerit" (lane), "triyaj" (triage).
- **İ9 — Kararı sonucuyla sorun, sınıf adıyla değil.** Her seçeneğin maliyetini yazın: süre,
  gereken onaylar, gereken kanıtlar.
  - Yanlış: "Hangi şeritten gitmeli? Önerim: CHANGE şeridi."
  - Doğru: "Önce kısa bir spec yazalım mı? Önerim: Evet, çünkü …"

### Süreç terimleri sözlüğü

Sohbette ve Türkçe belgelerde İngilizce süreç terimi yerine bu karşılıkları kullanın. Şablon
başlıkları, alan adları ve `Status:` değerleri İngilizce kalır (yukarıdaki Language bölümü).

| İngilizce (süreç belgelerinde) | Türkçe karşılığı |
|---|---|
| triage | işi sınıflandırma |
| lane: BUG / TRIVIAL / CHANGE | Ad kullanılmaz; sonucu yazılır: "önce hatayı gösteren test, sonra düzeltme" / "spec'siz tek commit" / "kısa spec ve plan" |
| segment | aşama (analiz, plan, geliştirme, inceleme, doğrulama) |
| gate | onay noktası |
| handoff | devir notu |
| entry check | giriş kontrolü |
| acceptance criterion (AC) | kabul kriteri |
| changed behavior (CB) | değişen davranış |
| preserved behavior (PB) | korunan davranış |
| characterization | bugünkü davranışın kaydı |
| blast radius | etki alanı (değişecek dosyalar) |
| plan drift | plandan sapma |
| recovery ramp (R-xx) | kurtarma yolu; numarayla birlikte ne yaptığını yazın |
| finding: real / noise / investigate | bulgu: gerçek / gürültü / araştırılacak |
| ship | teslim (spec `specs/done/` klasörüne taşınır) |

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
- **ANEW çekirdek dosyası değişti mi?** (`AGENTS.md`, `docs/conventions.md` → Writing rules,
  `workflows/`, `prompts/`, şablonlar, `docs/git.md`.) Değiştiyse sor: şablona taşınmalı mı? Evet
  ise şablon reposunda (`C:\Users\Talip\source\repos\ai-native-engineering-workspace`)
  `docs/adoptions/restaurant-web.md` → "Additions" tablosuna aday olarak bir satır eklenir.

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
- `scripts/comment-audit`: kod yorumlarını "Kod yorumları" kurallarına (KY1–KY6) göre ölçer; zorlamaz,
  `scripts/check` adımı değildir. `--diff <rev>` yalnız yorum ve boş satır değiştiğini doğrular.
