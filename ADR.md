# Restaurant.Web — Mimari Karar Kaydı (ADR)

> Bu dosya projedeki **mimari kararların tek kanonik kaydıdır**. Aynı içerik
> codebase-memory grafiğinde de tutulur (`manage_adr`), ama grafik yeniden
> indekslemede silinebildiği için **kaynak burasıdır** — grafik yalnızca aynadır.
>
> Kural: mimari bir karar alındığında (bir yaklaşım seçildi, bir alternatif
> reddedildi, bir tuzak yüzünden yön değişti) önce bu dosyaya yazılır, sonra
> grafiğe yansıtılır. Nasıl-çalıştırılır bilgisi buraya değil `README.md`'ye gider.

Son güncelleme: 2026-09-03 · Branch: REST-276 · HEAD: `6344792`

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

`WebDbContext` ve migration'lar **`Restaurant.Persistence`** projesindedir; hem bulut
host'u (`Restaurant.Web`) hem şube kutusu (`Restaurant.SiteController`) aynı şemayı ve
aynı migration setini kullansın diye host'un içinden çıkarıldı (REST-278). Design-time
factory host'ta kaldığı için migration eklerken iki proje de verilir:
`dotnet ef migrations add <Ad> --project shared/Restaurant.Persistence --startup-project apps/Restaurant.Web`.
Namespace'ler (`Restaurant.Web.Data`, `Restaurant.Web.Migrations`) taşımada bilinçli
olarak korundu — 141 migration dosyasının namespace'ini değiştirmek riski gereksiz
büyütürdü; yeniden adlandırma ayrı ve kozmetik bir iştir.

`dotnet run --project apps/Restaurant.Web -- --migrate-database` hem şemayı uygular hem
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
- **Barkod normalizasyonu**: barkodun ham değeri ve normalize edilmiş arama anahtarı
  ayrı kolonlarda tutulur; sayısal barkodlar GTIN-14'e doldurulur (UPC-A ile EAN-13
  yazılışı aynı değere düşsün) ve büyük harfe çevirme `ToUpperInvariant` ile
  **uygulamada** yapılır — SQL `UPPER()` Türkçe collation'da `'i' → 'İ'` üretip .NET
  tarafıyla uyuşmaz. Benzersizlik normalize kolonun üzerindeki filtreli unique
  index'le veritabanında zorlanır (REST-282).

## TRADEOFFS

| Karar | Alternatif | Neden bu | Bedeli |
| --- | --- | --- | --- |
| Tek host uygulama (Razor + API + SPA aynı origin) | Ayrı `HttpApi.Host` | Çerez tabanlı auth, CSRF'in ABP tarafından çözülmesi, tek dağıtım | Host projesi şişiyor; Razor ve React geçici olarak yan yana yaşıyor (strangler-fig) |
| Tek `WebDbContext` + `[ReplaceDbContext]` | Modül başına ayrı context/şema | Tek migration, modüller arası tutarlılık | Modüller fiziksel olarak ayrılamaz; ayrı deploy edilemez |
| Şube filtresi global query filter | Her sorguda açık `Where` | Unutulma riski yok, güvenlik varsayılan | Singleton+AsyncLocal gibi kırılgan bir sözleşme; filtreyi atlamak için bilinçli `IgnoreQueryFilters` gerekir |
| React ayrı repoda | Aynı repoda monorepo | Frontend kendi hızında ilerliyor | Sürüm eşleme el işi; build sırası (`kopyala → build`) zorunlu, aksi hâlde `/app` sessizce bozulur |
| Şube kutusu için Site Controller | Electron | Offline zorunluluğu, cihaz bağımsız POS | Ek bir dağıtım/senkron yüzeyi (REST-276, REST-293) |
| Kesintide PIN'i kutuda doğrulamak | Tam ABP Identity kopyası / vardiya başında çevrimiçi giriş | Çalınan kutu parola materyali taşımaz; kesintide şube açılabilir | Kullanıcı iptali senkron aralığı kadar gecikir |
| LAN sertifikasını bulutta yenileyip kutuya indirmek | Kutuda ACME + DNS API anahtarı / iç CA | Kutu bir sır daha az taşır; N şubede tek merkezî süreç | Uzun çevrimdışı kalan kutunun sertifikası eskir, alarm gerekir |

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

## ŞUBE KUTUSU (SITE CONTROLLER)

Offline çalışma zorunlu bir gereksinimdir. Şubede, terminallerin LAN üzerinden
konuştuğu ikinci bir host çalışır: `Restaurant.SiteController`. Akış:
**terminal tarayıcısı → LAN → kutu (SPA + API + yerel DB + cihaz adaptörleri) →
cihaz**. Kutu ayrıca buluta senkronlanır (REST-293).

### Offline kapsamı: yalnızca satış

Çevrimdışı çalışan tek akış satıştır. Raporlama, gün sonu raporları ve yönetim
ekranları bağlantı ister. Kutuda yalnızca son N gün verisi durur; donanım
(mini PC sınıfı) buna göre boyutlandırılır.

### Kutu ayrı bir uygulama değildir

Kutu, mevcut ABP modüllerini (`Order`, `Product`, `Inventory`, `Recipe`, `Shared`)
**aynen referanslayan ikinci bir host projesidir**. Neden: sipariş invariant'ları,
KDV, kampanya dağıtımı ve stok tüketimi tek kod tabanında kalmalıdır. İkinci bir
"hafif POS motoru" yazılırsa bulut ile şube zamanla ayrışır ve bu ayrışma para
farkı olarak ortaya çıkar.

Kutu **tek kiracı, tek şube** çalışır. `IMultiTenant` altyapısı korunur (veri
`TenantId` taşımalı, senkron buna dayanır) ama kiracı provizyonda sabitlenir.

### Kutunun istek hattı (buluttan farkları)

| Bileşen | Kutuda | Neden |
| --- | --- | --- |
| Tenant resolver | **Yok** — kiracı provizyonda sabit | Query-string resolver kimlik doğrulamayı ezip başka kiracıya erişim veriyordu (REST-245); kutuda çözülecek bir kiracı zaten yok |
| `CurrentOrganizationUnitMiddleware` | Kalır, şube açılışta sabitlenir | Sözleşme (Singleton + AsyncLocal) korunur; Scoped'a çevirmek EF query filter closure'ını ilk isteğe kilitler |
| `OnboardingEnforcementMiddleware` | **Yok** | Onboarding bulut akışıdır; kutu provizyonlanmış bir şubeye kurulur |
| `SessionLockEnforcementMiddleware`, `RequirePinSetupMiddleware` | Kalır | Vardiya güvenliği kesintide de geçerlidir |
| Auth bootstrap uç noktası | Middleware'lerden **istisna** | `/api/abp/application-configuration` PIN/kilit/OU zorlamalarından muaf değilse sonsuz login döngüsü oluşur (FED-160'ta canlıda yaşandı) |

### Kimlik

**Kutu kimliği:** her kutunun benzersiz kimliği vardır, provizyonda verilir;
tenant ve şube sınırı hem kutuda hem bulutta doğrulanır. Komutlar imzalı, süreli
ve tekrar oynatmaya karşı korumalıdır.

**Kullanıcı kimliği — kesintide PIN yerelde doğrulanır.** Kullanıcı listesi ve
`UserPin.PinHash` kutuya replike edilir; internet kesikken giriş PIN ile yerelde
doğrulanır. Parola ile tam giriş yalnızca çevrimiçidir ve **parola hash'i kutuya
replike edilmez**. Gerekçe: PIN kavramı projede zaten vardır (`UserPin`,
`RequirePinSetupMiddleware`, `SessionLockEnforcementMiddleware`) ve çalınan bir
kutu, parola doğrulama materyalini taşımaz — tehdit yüzeyi dar kalır.
Reddedilenler: tam ABP Identity kopyası (çalınan kutu tüm kimlik materyalini
taşır, iptal/rotasyon senkrona bağımlı hale gelir) ve "vardiya başında çevrimiçi
giriş" (kesinti vardiya başlamadan önce başlarsa şube hiç açılamaz).

PIN'in başarısız deneme sayacı ve kilidi kutuda yerel işler; senkron sonrası
buluta taşınır. Kullanıcı iptali (işten çıkarma) senkronla iner — kesinti
süresince iptal gecikmesi kabul edilmiştir, bu sürenin sınırı senkron aralığıdır.

### Kutu kimliği iptali (revoke)

Kutu provizyonda buluttan bir kimlik alır. **Revoke**, bu kimliğin bulut tarafında iptal
edilmesidir: kutu artık heartbeat gönderemez, senkron yapamaz, katalog güncellemesi
alamaz. Sebebi kutunun çalınması, şubenin kapanması, arızalı kutunun değiştirilmesi ya
da yanlış şubeye kurulmuş bir kutunun fark edilmesi olabilir.

**Revoke ile çevrimdışı olmak aynı şey değildir** ve kutu ikisini karıştırmaz.
Çevrimdışı olmak normal ve beklenen durumdur ("buluta ulaşamıyorum"); revoke bilinçli
bir karardır ("bulut beni tanımıyor"). İkisi farklı tepki doğurur.

**Karar:** revoke haberi kutuya ulaştığında kutu **açık vardiyayı tamamlar, vardiya
kapandıktan sonra yeniden açılmaz.**

Gerekçe: revoke bulut tarafında kolaydır ama kutunun asıl işi LAN'dadır ve orada buluta
ihtiyacı yoktur — revoke edilmiş bir kutu şubede satış yapmaya devam edebilir. Karşı
uçta, "revoke edilince anında dur" kuralı offline vaadini tehdit eder: kutu revoke
haberini ancak internete çıkabildiğinde alır, ve kötü kurgulanmış bir "haber alamazsam
dururum" mantığı tam da kesinti anında şubeyi kapatır. Vardiya sınırı bu ikisinin
ortasıdır: kimse satışın ortasında kalmaz, kutu da süresiz çalışmaz.

Çalınma gibi acil durumlar için ayrı bir **anında kilit** komutu bulunur; o da yalnızca
internet varken işler. İnternetsiz çalınan bir kutu için tek gerçek koruma disk
şifrelemesidir — bu bilinçli olarak kabul edilmiştir.

### Veri ve saat

Kutu diski şifrelenir (BitLocker); cihaz ve sağlayıcı sırları UI'da ve loglarda
bulunmaz. PAN/CVV saklanmaz. LAN sertifikası buluta yenilenip kutuya dosya olarak
iner — kutuda ACME istemcisi ve DNS API anahtarı **yoktur** (REST-307).

**Zaman damgasını kutu vurur.** Kutunun saati kayarsa mali belge, kasa oturumu ve
senkron sıralaması bozulur; NTP zorunludur ve saat sıçraması alarm üretir.

### Cihaz ve komut tablolarının yeri

`SiteController`, `HardwareTerminal`, `Device` ve `DeviceCommand` tabloları **ortak
şemada** (`Restaurant.Persistence`) durur; kutuya özel ikinci bir DbContext veya
migration seti açılmaz. Kayıt tabloları (kutu/terminal/cihaz) zaten buluta aittir;
`DeviceCommand` kuyruğu ise yalnızca kutuda dolar ve bulut veritabanında boş kalır.

Boş bir tablonun maliyeti yoktur; buna karşılık ikinci bir migration seti "tek migration
seti" kararını bozar ve kutu güncellemesini (REST-309) belirgin biçimde zorlaştırır —
her güncellemede iki şemanın birbirine göre sürümünü de yönetmek gerekirdi.

### Hata semantiği

Kutu içi `DeviceCommand`/`PrintJob` teslimi **at-least-once + deduplication**'dır.
Her komut türü bir idempotency anahtarı taşır; aynı anahtarla gelen ikinci istek
yeni iş üretmez. Timeout sonrası retry üstel backoff ile yapılır, tükendiğinde iş
dead-letter'a düşer ve manuel müdahale kuyruğunda görünür.

**Ödemede Unknown otomatik tekrar edilmez.** Yalnızca sağlayıcı durum sorgusu veya
manuel mutabakat sonuçlandırır; `Payment` kaydı **yalnızca kesin cihaz onayından
sonra** oluşur.

### İki kesinti türü ayrı ele alınır

| Durum | Teknik | Kullanıcıya |
| --- | --- | --- |
| **İnternet yok** | Kutu çalışıyor, satış devam eder, senkron birikir | Bilgilendirme; kasiyer hiçbir şey yapmaz |
| **Kutuya ulaşılamıyor** | Şube durur | Prosedür devreye girer: yedek kutu, kâğıt adisyon, yalnız nakit |

İkisinin mesajı ve destek prosedürü farklıdır (REST-292 runbook).

### Operasyon

Kutu yazılımı merkezden güncellenir; bulut, desteklediği **asgari kutu sürümünü**
ilan eder ve altındaki kutu senkron yapamaz. Kutunun **tek arıza noktası olduğu
kabul edilmiştir**; karşılığında verilen garanti, kutu değiştirildiğinde son
senkronlanmış duruma dönülebilmesidir (REST-303).

### Açık maddeler

- **Ödeme adaptörü sözleşmesi** — Token/Beko X30 TR'nin yerel yolu üreticiden
  yazılı teyit bekliyor (REST-280). Kesintide kart, cihazda manuel tutar
  girişiyle alınır; bu yol entegrasyon gerektirmez.
- **Kutu güncelleme mekanizmasının kendisi** (paketleme, rollback) ayrı bir iş
  olarak tanımlanmamıştır.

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
| 2026-09-03 | Offline kapsamı **yalnızca satış**; raporlama/gün sonu/yönetim bağlantı ister (REST-280) | Kabul |
| 2026-09-03 | Kesintide giriş: **PIN kutuda yerel doğrulanır**, parola hash'i replike **edilmez** (REST-277) | Kabul |
| 2026-09-03 | LAN HTTPS: public DNS + Let's Encrypt, sertifikayı bulut yeniler kutuya iner; iç CA ve hosts **reddedildi** (REST-307) | Kabul |
| 2026-09-03 | Kesintide kart ödemesi cihazda **manuel tutar girişiyle** alınır; offline vaadi ÖKC entegrasyonuna bağlı değil (REST-280) | Kabul |
| 2026-09-03 | Yeni ekranlar yalnızca React'te; Razor'a yeni form eklenmez, arayüz işleri FED projesinde açılır (FED-177, FED-178) | Kabul |
| 2026-09-03 | Revoke edilen kutu **açık vardiyayı tamamlar, sonra yeniden açılmaz**; acil durum için ayrı anında kilit (REST-281) | Kabul |
| 2026-09-03 | Kutu/terminal/cihaz ve `DeviceCommand` tabloları **ortak şemada**; kutuya özel ikinci migration seti yok (REST-281) | Kabul |

## Bilinen tutarsızlıklar

- `README.md` ve `Restaurant.Web/Data/WebDbSchemaMigrator.cs` içindeki yorum
  `WebMigrationsDbContext`'ten "migration'ların tek kaynağı" diye söz ediyor; böyle
  bir sınıf artık kodda yok, migrator doğrudan `WebDbContext` çözüyor. Doküman ya da
  kod birinden biri düzeltilmeli.
- Depoda **16 test temiz HEAD'de başarısız** (2026-09-03'te ayrı worktree ile doğrulandı):
  shared 7, recipe 6, inventory 2, product 1; order temiz. Aralarında saf string eşleşmesi
  yapan `OnboardingEnforcementPolicy_Tests` gibi altyapıdan bağımsız testler de var.
  Sahibi belirlenmemiş; yeşil bir taban olmadan regresyon tespiti zorlaşıyor.
- `OrderSequence` entity'si ve tablosu var ama hiçbir yerden çağrılmıyor; sipariş
  numarası `OrderManager.GenerateOrderNumberAsync` içinde rastgele son ekle üretiliyor
  ve bu, gün içinde çakışma üretebiliyor (REST-308). Entity bilinçli olarak bırakıldı.
