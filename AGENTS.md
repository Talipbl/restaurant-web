# AGENTS.md — Restaurant.Web Codex çalışma kuralları

Bu dosya, `CLAUDE.md` kurallarının Codex çalışma biçimine uyarlanmış özetidir.
Mimari kararların kanonik kaynağı `ADR.md`, çalıştırma bilgisi `README.md`'dir.
Bu dosyalardaki bilgileri buraya kopyalama; görev sırasında gerektiğinde doğrudan oku.

## İletişim ve karar verme

- Kullanıcıya verilen bütün mesajlar, araç güncellemeleri ve sonuçlar Türkçe olmalıdır.
- Kullanıcının önerisini otomatik kabul etme: kodu ve mevcut mimariyi incele; gerçekten
  faydalıysa uygula, daha güvenli veya daha sade bir seçenek varsa gerekçesiyle öner.
- Makul ve geri alınabilir varsayımlarla ilerle. Kapsamı veya sonucu maddi biçimde
  değiştirecek seçimlerde kullanıcıdan yönlendirme iste.
- Yeni kod yorumları Türkçe yazılır; kod ve sembol adları mevcut proje konvansiyonunu izler.

## Git ve çalışma ağacı güvenliği

- Otomatik commit atma. Yalnız kullanıcı açıkça istediğinde ve yalnız o iş için commit at.
- `git stash`, `git reset --hard` ve kullanıcı değişikliklerini geri alan komutları kullanma.
- Riskli git veya dosya işleminden önce `git status --short --branch` çalıştır.
- Kirli çalışma ağacındaki kullanıcı değişikliklerini koru; ilgisiz dosyaları düzenleme veya
  stage etme.
- Branch adı Jira anahtarı olmalıdır (`REST-295`, `FED-160`); ana dal `master`dır. Kirli
  ağaçta güvenli branch değişimi mümkün değilse değişiklik yapma, uyumsuzluğu raporla.
- Baseline karşılaştırmasında önce stack trace ve `git diff`/`git log -p` kullan; gerçekten
  gerekirse ayrı bir `git worktree` oluştur.

## Kod düzenleme ve araştırma

- Dosya aramada önce `rg`/`rg --files` kullan.
- Dosya değişikliklerinde Codex `apply_patch` aracını kullan; basit düzenleme için
  PowerShell/Python/sed ile dosyayı baştan yazma.
- Uzun build/test çıktılarını mümkün olduğunca hata ve özet satırlarıyla sınırla.
- Jira'dan yalnız görev için gereken alanları getir.
- Tarayıcıyı geliştirme doğrulaması için açma. Belirsiz bir canlı test ihtiyacında önce sor.

## Mimari sınırlar

- Bağımlılık yönü `apps → modules → restaurant.shared` şeklindedir. Modüller arası doğrudan
  bağımlılık yerine shared sözleşmeleri veya ABP event bus kullan.
- İş kuralları `*Manager` domain servislerinde tutulur; AppService orkestrasyon ve erişim
  sınırı olarak ince kalır. Domain testlerinin ağırlığı `*.Tests/DomainServices` altındadır.
- Klasör/proje adı tekildir (`restaurant.device`, `Restaurant.Device.Domain`). Namespace,
  yalnız kök ad entity adıyla çakışıyorsa çoğuldur (`Restaurant.Devices`); aksi hâlde tekildir.
- HTTP controller'ları elle yaz. Conventional auto-routing kapalıdır; yeni endpoint'i
  `*.HttpApi/Controllers` altında tanımla ve route/controller sözleşmesini test et.
- BranchBox'a açılan HTTP yüzeyi yalnız offline satış kapsamıdır. Shared şube uçları
  `Restaurant.Shared.BranchBox.HttpApi`, bulut yönetim uçları `Restaurant.Shared.HttpApi`
  içinde kalır. Diğer modüllerde BranchBox beyaz listesini ayrıca doğrula.
- Tek fiziksel şema ve migration seti `Restaurant.Persistence` içindedir. Host veya kutu için
  ikinci DbContext/migration seti oluşturma.
- `ICurrentOrganizationUnit` ve benzeri EF query-filter bağlamları Singleton + AsyncLocal
  olmalıdır; Scoped'a çevirme.
- Kiracı veya şube izolasyonunu delen bulgular P0'dır ve özellik işinden önce düzeltilir.

## Uygulama konvansiyonları

- Bire bir DTO eşlemelerinde Mapster convention kullan; gereksiz mapping tanımı yazma.
  Hesaplanmış/farklı adlı alanları tek `IRegister` içinde tanımla.
- Çağrı yerinde `ObjectMapper.Map<TSource, TDestination>()` kullan; `.Adapt<>()` kullanma.
  Mapster eşlemesini yalnız build ile değil çalışma zamanı testiyle doğrula.
- Davranış değiştiren yeni özellikler varsayılan kapalı gelmeli; önce idempotent backfill,
  sonra feature flag açılışı yapılmalı. Güvenlik/izolasyon zorlamalarında ADR'deki
  “güvenlik varsayılan açık” ilkesi önceliklidir.
- Kiracıya ait olgusal veri entity, davranış değiştiren kiracı ayarı ABP Setting olmalıdır.
- Kullanıcıya görünen metinleri `tr/en/ru` üçlüsüne aynı değişiklikte ekle.
- İş hatalarını ilgili modülün `*ErrorCodes` sabitleriyle üret.
- ABP'de mevcut çözüm varsa framework davranışını yeniden yazma.
- Veri dönüşümleri ve migration işlemleri idempotent olmalıdır.

## Doğrulama

- Yeni davranışta test sınıfı yaz. Test pratik değilse başarılı build ile birlikte açık kod
  incelemesi yap ve eksik doğrulamayı sonuçta belirt.
- Bug fix'te mümkünse hatayı fiilen üret, düzeltmeden sonra aynı senaryonun geçtiğini göster.
- Solution doğrulaması:

  `dotnet build Restaurant.Web.slnx`

- Test projeleri solution Debug build'ine dahil değildir; ilgili projeyi doğrudan çalıştır:

  `dotnet test modules/<modül>/<Proje>.Tests/<Proje>.Tests.csproj`

- Yeni migration komutu:

  `dotnet ef migrations add <Ad> --project persistence/Restaurant.Persistence --startup-project apps/Restaurant.Web`

- Şema ve seed doğrulaması gerektiğinde:

  `dotnet run --project apps/Restaurant.Web -- --migrate-database`

- Tamamlamadan önce `git diff --check`, ilgili testler ve solution build sonucunu kontrol et.
  Mevcut paket güvenlik uyarılarını veya çevresel test engellerini gizleme.

## Sık tuzaklar

- ABP, varsayılana eşit Setting değerini silebilir; “değer yazıldı mı” sinyali gerekiyorsa
  `forceToSet` kullan.
- `[ExposeServices]` somut tipi varsayılan olarak kaydetmez; gerekiyorsa
  `IncludeSelf = true` kullan ve testte sözleşme arayüzünü çöz.
- ABP DbContext'i modül assembly'sinden tarar; modül olmayan projeye taşımak
  `[ReplaceDbContext]` kaydını sessizce bozabilir.
- Tenant resolver'lar `UseUnitOfWork` öncesinde çalışır; resolver içinde repository kullanma.
- Normalizasyonu SQL `UPPER()` ile değil uygulamada `ToUpperInvariant()` ile yap.
- Statik asset sırası `kopyala → build` olmalıdır.
- Antiforgery header'ı `RequestVerificationToken`; XSRF çerezi application-configuration
  çağrısıyla oluşur.
- `ForwardedHeaders` güven listelerini temizleyip boş bırakma.
- Parola değişiminde `RemovePassword` + `AddPassword` çifti atomik değildir.

## İş bitiminde öğrenme turu

Bitirmeden önce “koddan doğrudan okunamayan ne öğrendim?” diye kontrol et:

- Mimari karar: önce `ADR.md`, sonra mevcutsa codebase-memory ADR aynası.
- Framework/canlı ortam tuzağı: bu dosyanın “Sık tuzaklar” bölümü ve mevcut proje hafızası.
- Çalışma tarzı kuralı: bu dosya.
- Yalnız koddan okunabilen bilgi: ayrıca dokümante etme.

