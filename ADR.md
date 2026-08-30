# Restaurant.Web — Mimari Karar Kaydı (ADR)

> Bu dosya projedeki **mimari kararların tek kanonik kaydıdır**. Aynı içerik
> codebase-memory grafiğinde de tutulur (`manage_adr`), ama grafik yeniden
> indekslemede silinebildiği için **kaynak burasıdır** — grafik yalnızca aynadır.
>
> Kural: mimari bir karar alındığında (bir yaklaşım seçildi, bir alternatif
> reddedildi, bir tuzak yüzünden yön değişti) önce bu dosyaya yazılır, sonra
> grafiğe yansıtılır. Nasıl-çalıştırılır bilgisi buraya değil `README.md`'ye gider.

Son güncelleme: 2026-08-30 · Branch: REST-266 · HEAD: `fc386e6`

---

## PURPOSE

Çok kiracılı (multi-tenant), çok şubeli bir restoran işletme platformu. Kapsam:
ürün/reçete yönetimi, stok ve mal kabul, sipariş/adisyon ve mutfak akışı, kasa ve
gün sonu, raporlama, kiracı onboarding'i ve şube bazlı güvenlik (PIN, oturum kilidi).

Tek bir ASP.NET Core uygulaması hem Razor Pages arayüzünü hem REST API'yi hem de
`/app` altındaki React SPA'yı aynı origin'den sunar.

## STACK

| Katman | Seçim |
| --- | --- |
| Framework | ABP Framework, .NET 10, "Application (Single Layer)" startup template |
| Veri | EF Core + SQL Server (`ConnectionStrings:Default`) |
| Kimlik | OpenIddict (token) + çerez tabanlı same-origin oturum (React tarafı için) |
| UI | Razor Pages (mevcut) + React/Vite SPA (`restaurant-web-ui`, ayrı repo, `/app`) |
| Docs | `docs/` altında ayrı bir Next.js geliştirici portalı (Scalar API reference) |
| Test | xUnit + ABP integration test altyapısı, modül başına `*.Tests` projesi |
| Dağıtım | Docker + docker-compose (`etc/docker`), `etc/build/build-images-locally.ps1` |

Dil kuralı: kod içi yorumlar ve commit mesajları Türkçe/İngilizce karışık; yeni
yorumlar Türkçe yazılıyor.

## ARCHITECTURE

### Modül topolojisi

`modules/` altında beş ABP modülü, her biri klasik ABP dikey dilimi
(`Domain.Shared / Domain / Application.Contracts / Application / EntityFrameworkCore / HttpApi / Web / Tests`):

- `restaurant.shared` — çekirdek. Kiracı, şube (OU), güvenlik, onboarding, ayarlar,
  ortak raporlama. Diğer tüm modüller buna bağımlı.
- `restaurant.product`, `restaurant.recipe`, `restaurant.inventory`, `restaurant.order`

Bağımlılık yönü tek yönlü: `Web → modüller → shared`. Grafik ölçümü de bunu
doğruluyor (`Web → restaurant` 127 çağrı, ters yön 38; `restaurant` = core katman).
Modüller birbirine doğrudan değil, `shared` üzerinden veya ABP event bus ile bağlanır.

### Tek DbContext, çok arayüz

`WebDbContext` host uygulamada tanımlı; her modülün `I*DbContext` arayüzünü
(`ISharedDbContext`, `IOrderDbContext`, …) `[ReplaceDbContext]` ile üstlenir. Yani
modüller kendi arayüzlerine karşı yazılır, çalışma zamanında tek fiziksel context
kullanılır — tek migration seti, tek transaction, modüller arası join mümkün.

Migration'lar `Restaurant.Web/Migrations` altında tek yerde toplanır.
`dotnet run --project Restaurant.Web -- --migrate-database` hem şemayı uygular hem
seed contributor'ları çalıştırır.

### Şube (OrganizationUnit) izolasyonu

Kiracı izolasyonunun altında ikinci bir izolasyon katmanı var: şube.

- `ICurrentOrganizationUnit` → `CurrentOrganizationUnit`, **Singleton + AsyncLocal**
  olarak kayıtlı (ABP'nin `ICurrentTenant` deseniyle aynı).
- `OrganizationUnitFilteredDbContext<T>` global query filter ile tüm sorguları aktif
  şubeye daraltır.
- `CurrentOrganizationUnitMiddleware` isteği okuyup şubeyi set eder.

**Neden Singleton:** EF Core modeli (ve query filter closure'ını) DbContext tipi
başına bir kez üretip process ömrü boyunca cache'ler. Servis Scoped olsaydı closure
modeli ilk tetikleyen isteğin örneğine ve o anki `Id` değerine sonsuza dek
kilitlenirdi — sonraki tüm kullanıcılar o ilk şubenin verisini görürdü. AsyncLocal,
tek örnek üzerinden request başına ayrı değer taşıyarak bunu çözer.
Grafikte `CurrentOrganizationUnit.Change` fan-in = 202 ile en yoğun düğüm; bu
sözleşme kırılırsa etkisi her yere yayılır.

### İstek hattı (WebModule.OnApplicationInitialization)

```
ForwardedHeaders → RequestLocalization → HttpsRedirection → CorrelationId
→ Routing → Cors → RateLimiter → MapAbpStaticAssets → SecurityHeaders
→ Authentication → OpenIddictValidation
→ MultiTenancy → TenantResolutionGuardMiddleware
→ UnitOfWork → DynamicClaims
→ SessionLockEnforcementMiddleware
→ Authorization
→ CurrentOrganizationUnitMiddleware
→ OnboardingEnforcementMiddleware
→ RequirePinSetupMiddleware
→ Swagger → Auditing → Endpoints
```

Sıra kritik ve tesadüfi değil:

- Kiracı çözümlemesi `UseUnitOfWork`'ten **önce** çalışır → tenant resolver'ların
  içinden repository'e dokunulamaz (UoW yok, patlar).
- `TenantResolutionGuardMiddleware`, `UseMultiTenancy`'nin hemen ardından gelir;
  `?__tenant=` gibi yollarla kimlik doğrulamayı ezip başka kiracının verisine
  ulaşılmasını engeller (REST-245).
- Şube, oturum kilidi ve onboarding zorlaması `UseAuthorization`'dan sonradır —
  kimliği bilinmeyen istek için şube/onboarding kararı verilmez.

## PATTERNS

- **Domain Manager**: iş kuralları `*Manager` domain servislerinde
  (`OrderManager`, `TenantProfileManager`, `OnboardingTokenManager`, …), AppService
  ince kalır. Testlerin ağırlığı `*.Tests/DomainServices` altında.
- **El ile HTTP controller**: ABP'nin conventional auto-routing'i kapalı. AppService
  yazmak endpoint üretmez; `*.HttpApi/Controllers` altına controller elle eklenir ve
  Swagger'da doğrulanır (bkz. commit `91d351e`).
- **Ayar mı entity mi**: davranışı değiştiren, kiracı bazında açılıp kapanan şeyler
  ABP **Setting** (`*SettingDefinitionProvider`); kiracıya ait olgusal veri **entity**
  (ör. `TenantProfile`). Onboarding bu ayrımın referans örneği (REST-266).
  Tuzak: ABP, varsayılana eşit değer yazıldığında ayar satırını siler; "yazıldı mı"
  sinyali gerekiyorsa `forceToSet` şart.
- **Feature flag ile kademeli açılış**: davranış değiştiren yeni zorlamalar
  varsayılan **kapalı** gelir (`App:Onboarding:EnforcementEnabled`), önce backfill
  çalışır, sonra açılır. Aksi hâlde mevcut kiracılar hiç görmemesi gereken bir akışa
  kilitlenir.
- **Backfill ≠ seed**: geçmiş kiracıları muaf tutan backfill `IDataSeedContributor`
  değildir, `--migrate-database` akışında bir kez çalışır ve idempotenttir; sonradan
  oluşan kiracılara dokunmaz.
- **Mapping**: bire bir eşlemeler için tanım yazılmaz, Mapster convention'ına
  güvenilir; yalnızca hesaplanmış alanlar tanımlanır.
- **Lokalizasyon**: her kullanıcıya görünen metin `tr/en/ru` üçlüsünde eşzamanlı
  eklenir; hata kodları `*ErrorCodes` sabitlerinden gelir.

## TRADEOFFS

| Karar | Alternatif | Neden bu | Bedeli |
| --- | --- | --- | --- |
| Tek host uygulama (Razor + API + SPA aynı origin) | Ayrı `HttpApi.Host` | Çerez tabanlı auth, CSRF'in ABP tarafından çözülmesi, tek dağıtım | Host projesi şişiyor; Razor ve React geçici olarak yan yana yaşıyor (strangler-fig) |
| Tek `WebDbContext` + `[ReplaceDbContext]` | Modül başına ayrı context/şema | Tek migration, modüller arası tutarlılık | Modüller fiziksel olarak ayrılamaz; ayrı deploy edilemez |
| Şube filtresi global query filter | Her sorguda açık `Where` | Unutulma riski yok, güvenlik varsayılan | Singleton+AsyncLocal gibi kırılgan bir sözleşme; filtreyi atlamak için bilinçli `IgnoreQueryFilters` gerekir |
| React ayrı repoda | Aynı repoda monorepo | Frontend kendi hızında ilerliyor | Sürüm eşleme el işi; build sırası (`kopyala → build`) zorunlu, aksi hâlde `/app` sessizce bozulur |
| Şube kutusu için Site Controller | Electron | Offline zorunluluğu, cihaz bağımsız POS | Ek bir dağıtım/senkron yüzeyi (REST-276, REST-293) |

## PHILOSOPHY

1. **Güvenlik varsayılan olarak açık, özellik varsayılan olarak kapalı.** İzolasyon
   (kiracı, şube) framework seviyesinde zorlanır; davranış değiştiren yenilikler
   flag arkasında, backfill'den sonra açılır.
2. **Framework'ü yeniden yazma.** ABP'nin hazır çözümü varsa (bilinmeyen host 404'ü,
   host-only izin engeli, antiforgery) o kullanılır; önce ABP'de var mı diye bakılır.
3. **Yorum, davranışın kanıtı değildir.** Kod içi yorumdan taşınan her bilgi çalışan
   kod ve testle doğrulanır (`docs/QUALITY.md`).
4. **Migration ve veri dönüşümleri idempotent.** İki kez çalışması zarar vermemeli.
5. **Kiracıya sızıntı = P0.** Kiracı/şube sınırını delen her bulgu, özellik işinden
   önce gelir.

---

## Karar günlüğü

| Tarih | Karar | Durum |
| --- | --- | --- |
| — | Ayrı `HttpApi.Host` **yok**; React ilerledikçe Razor Pages strangler-fig ile sökülüyor | Kabul |
| — | Kiracı adresleme: slug'lı subdomain + doğrulanmış özel alan adı, iki katmanlı resolver (REST-235) | Kabul |
| — | React `/app` altında same-origin; OIDC/token sökülüp çerez auth'a geçiş (FED-155) | Kabul |
| — | Dev sertifikası: `*.localhost` wildcard **reddedildi** (Chromium `ERR_CERT_COMMON_NAME_INVALID`); açık SAN listesi + PEM (FED-163) | Kabul |
| — | Onboarding: davranış değiştiren → Setting, kiracı olgusu → `TenantProfile` entity (REST-266) | Kabul |
| — | Şube kutusu: Site Controller seçildi, Electron **reddedildi** (REST-276, REST-293) | Kabul |
| 2026-08-30 | Mimari kararların kanonik kaydı bu dosya; codebase-memory ADR'si yalnızca ayna | Kabul |

## Bilinen tutarsızlıklar

- `README.md` ve `Restaurant.Web/Data/WebDbSchemaMigrator.cs` içindeki yorum
  `WebMigrationsDbContext`'ten "migration'ların tek kaynağı" diye söz ediyor; böyle
  bir sınıf artık kodda yok, migrator doğrudan `WebDbContext` çözüyor. Doküman ya da
  kod birinden biri düzeltilmeli.
