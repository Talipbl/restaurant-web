# Restaurant.Web — Mimari Karar Kaydı (ADR)

> Bu dosya, **2026-10-01'e kadar alınan mimari kararların kanonik kaydıdır** (tarihsel taban).
> Aynı içerik codebase-memory grafiğinde de tutulur (`manage_adr`), ama grafik yeniden
> indekslemede silinebildiği için **kaynak burasıdır** — grafik yalnızca aynadır.
>
> Kural (2026-10-01'den itibaren, bkz. `docs/decisions/0004-anew-gecisi.md`): yeni mimari
> kararlar buraya değil `docs/decisions/` altına, karar başına bir dosya olarak yazılır
> (`prompts/adr.md`); bu dosyanın karar günlüğüne yeni satır eklenmez. Buradaki bir kararı
> değiştiren yeni ADR, eskisine başlık adıyla atıf yapar. Bu dosyada yalnız olgu düzeltmesi
> yapılır. Nasıl-çalıştırılır bilgisi buraya değil `README.md`'ye gider.

Karar içeriği 2026-09-27'ye kadardır (karar günlüğünün en geç tarihli satırı). 2026-10-01'de yalnız olgu
düzeltmesi yapıldı: bu başlık, STACK tablosunun "Docs" satırı ve dil kuralı notu.

---

## PURPOSE

Çok kiracılı (multi-tenant), çok şubeli bir restoran işletme platformu. Kapsam:
ürün/reçete yönetimi, stok ve mal kabul, sipariş/adisyon ve mutfak akışı, kasa ve
gün sonu, raporlama, kiracı onboarding'i ve şube bazlı güvenlik (PIN, oturum kilidi).

Tek bir ASP.NET Core uygulaması REST API'yi, `/app` altındaki React SPA'yı ve yalnızca
hesap akışları için kalan Razor sayfalarını (`/Account/*`) aynı origin'den sunar.

## STACK

| Katman | Seçim |
| --- | --- |
| Framework | ABP Framework, .NET 10, "Application (Single Layer)" startup template |
| Veri | EF Core + SQL Server (`ConnectionStrings:Default`) |
| Kimlik | OpenIddict (token) + çerez tabanlı same-origin oturum (React tarafı için) |
| UI | React/Vite SPA (`restaurant-web-ui`, ayrı repo, `/app`); Razor yalnız `/Account/*` (giriş, çıkış, davet) — LeptonXLite teması bunun için kalır |
| Docs | `docs/` 2026-10-01'den beri proje kurallarını taşır (`AGENTS.md` oraya işaret eder). Eskiden burada anılan Next.js geliştirici portalı (Scalar API reference) bu depoda izlenmiyor |
| Test | xUnit + ABP integration test altyapısı, modül başına `*.Tests` projesi |
| Dağıtım | Docker + docker-compose (`etc/docker`), `etc/build/build-images-locally.ps1` |

Dil kuralı: geçmişteki kod içi yorumlar ve commit mesajları Türkçe/İngilizce karışıktır; güncel
kural `docs/conventions.md` "Language" bölümündedir (yeni yorumlar ve commit özetleri Türkçe).

## ARCHITECTURE

### Modül topolojisi

Depo dört üst klasöre ayrılır:

| Klasör | İçerik |
| --- | --- |
| `apps/` | Çalıştırılabilir host'lar ve testleri: `Restaurant.Web` (bulut), `Restaurant.BranchBox` (şube kutusu) |
| `modules/` | ABP iş modülleri, her biri klasik dikey dilim ve kendi `*.Tests` projesi |
| `persistence/` | `Restaurant.Persistence` — `WebDbContext` ve tek migration seti |

`modules/` altında altı ABP modülü
(`Domain.Shared / Domain / Application.Contracts / Application / EntityFrameworkCore / HttpApi / Tests`):

- `restaurant.shared` — çekirdek. Kiracı, şube (OU), güvenlik, onboarding, ayarlar,
  ortak raporlama. Diğer tüm modüller buna bağımlı.
- `restaurant.device` — şube kutusu kayıt defteri (`BranchBox`), donanım terminali/cihaz
  envanteri ve cihaz komut kuyruğu (REST-281). `shared`'a bağımlı, tersi değil.
- `restaurant.sync` — şube-bulut senkronu (REST-296). **Tek istisna: modüller üstüdür** ve
  `product`, `order`, `device`, `shared`'a birden bağımlıdır; çünkü kutuya inen katalog
  bunların hepsinden beslenir. Bağımlılık tek yönlüdür — hiçbir modül `sync`'i tanımaz.
- `restaurant.product`, `restaurant.recipe`, `restaurant.inventory`, `restaurant.order`

Bağımlılık yönü tek yönlü: `apps → modüller → shared`. Grafik ölçümü de bunu
doğruluyor (`Web → restaurant` 127 çağrı, ters yön 38; `restaurant` = core katman).
Modüller birbirine doğrudan değil, `shared` üzerinden veya ABP event bus ile bağlanır.

**Modül adı = ABP modülü, `shared/` klasörü YOK.** Kökteki paylaşılan proje klasörü
`persistence/` adını taşır; `modules/restaurant.shared` ile karışmasın diye. Eskiden ikisi de
"shared" idi ve aynı kelime iki farklı şeyi anlatıyordu.

**Adlandırma: klasör ve proje TEKİL, namespace gerekirse çoğul.**

| | Kural | Örnek |
| --- | --- | --- |
| Klasör | `restaurant.<tekil>` | `restaurant.device` |
| Proje | `Restaurant.<Tekil>.<Katman>` | `Restaurant.Device.Domain` |
| Namespace | Modülün kök adı bir **entity adıyla çakışıyorsa çoğul**, yoksa tekil | `Restaurant.Devices.Entities` |

Namespace'in çoğullaşması keyfi değil: `Product`, `Recipe` ve `Device` aynı zamanda birer
entity adı, ve C#'ta `Restaurant.Device` namespace'i ile `Device` tipi aynı kapsamda
çözümlenirken çakışıyor. Bu yüzden `Restaurant.Products`, `Restaurant.Recipes`,
`Restaurant.Devices`; buna karşılık `Restaurant.Inventory`, `Restaurant.Order`,
`Restaurant.Shared` tekil — o adlarda entity yok.

Uyarı: `Product` ve `Recipe` modüllerinde `<RootNamespace>` tekil yazılmış ama hiçbir dosya
o namespace'i kullanmıyor; orası hatalı, örnek alınmamalı. `restaurant.device` doğrusunu
yapar (`<RootNamespace>Restaurant.Devices</RootNamespace>`).

### Tek DbContext, çok arayüz

`WebDbContext` host uygulamada tanımlı; her modülün `I*DbContext` arayüzünü
(`ISharedDbContext`, `IOrderDbContext`, …) `[ReplaceDbContext]` ile üstlenir. Yani
modüller kendi arayüzlerine karşı yazılır, çalışma zamanında tek fiziksel context
kullanılır — tek migration seti, tek transaction, modüller arası join mümkün.

`WebDbContext` ve migration'lar **`Restaurant.Persistence`** projesindedir; hem bulut
host'u (`Restaurant.Web`) hem şube kutusu (`Restaurant.BranchBox`) aynı şemayı ve
aynı migration setini kullansın diye host'un içinden çıkarıldı (REST-278). Design-time
factory host'ta kaldığı için migration eklerken iki proje de verilir:
`dotnet ef migrations add <Ad> --project persistence/Restaurant.Persistence --startup-project apps/Restaurant.Web`.
Namespace'ler `Restaurant.Persistence.Data` / `Restaurant.Persistence.Migrations`; klasör
`persistence/`. EF, migration'ları assembly ve `[Migration]` attribute'undan bulduğu için
namespace'in taşınması uygulanmış migration geçmişini etkilemez.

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

**`Change` geri alınamaz.** `ICurrentTenant.Change`'in aksine imza `void`'dir, kapsam
döndürmez: set edilen değer o async akışta kalır. HTTP isteğinde bu doğru davranıştır
(middleware başta set eder, istek biter). Arka plan worker'ında ise akış süreç ömrü
kadar yaşar — `Change` çağıran bir worker turu, ambient şubeyi sonraki turlara ve o
akışta çalışan her şeye devreder. Kutuda tek şube olduğu için bugün zararsızdır
(`BranchBoxHeartbeatCollector.GetTerminalCountAsync`), ama çok şubeli bir host'ta
worker'dan `Change` çağırmak sızıntı üretir; oradaki doğru yol her tur için ayrı
scope'ta değeri açıkça set etmektir.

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
konuştuğu ikinci bir host çalışır: `Restaurant.BranchBox`. Akış:
**terminal tarayıcısı → LAN → kutu (SPA + API + yerel DB + cihaz adaptörleri) →
cihaz**. Kutu ayrıca buluta senkronlanır (REST-293).

### Offline kapsamı: satış + şube stok operasyonları + geçmiş

**REST-319 ile revize edildi.** Önceki karar (2026-09-03) "offline kapsamı yalnızca
satış" diyordu; kutuda yalnızca son N günün verisi duracaktı. Bu, kutunun buluttan
bağımsız şube çalışma noktası olması hedefini karşılamıyordu: şube geçmiş bir adisyonu
ya da kasa hareketini görmek için buluta gitmek zorunda kalıyordu.

REST-329 ile şubede fiziksel olarak gerçekleşen mal kabul, sayım, üretim, manuel stok
hareketi, tedarikçi iadesi ve transfer yaşam döngüsü de kutuda yazılabilir. Bunlar katalog
ve reçete yönetimi değildir; kutu yerel transaction ile olgusal kaydı ve sync outbox'ı
birlikte yazar. Bulut portalından gelen aynı operasyon ise doğrudan bulut DB'ye yazılmaz:
aktif kutuya kalıcı bir komut bırakılır, kutu aktör/yetki/şube kapsamını yeniden doğrulayarak
uygular ve oluşan normal sync komutunu buluta replay eder. Komut inbox'ı idempotency sağlar;
bulut komutu ancak replay aynı transaction'da kabul edilince tamamlanmış sayar.

Şubenin kendi geçmişi — sipariş, ödeme, kasa oturumu, iş günü, stok hareketi, reçete —
kutuda bulunur ve bulut kapalıyken açılabilir. Geçmiş kayıtlar doğrudan düzenlenemez;
geçişten sonraki operasyonel olguların tek yazarı kutudur.

Sınırlar:

- **Cross-branch yoktur.** Başka şubenin verisi kutuda bulunmaz; konsolide raporlama
  bulut portalının sorumluluğunda kalır.
- **Yönetim ekranları hâlâ bağlantı ister.** Kutuya inen geçmiş, okuma yüzeyidir.
- Geçmiş penceresi bölüm bazında yapılandırılır: katalog, reçete ve tanım verisi tam;
  operasyonel geçmiş varsayılan **12 ay**. Donanım (mini PC sınıfı) buna göre
  boyutlandırılır.

Kapsamın entity bazındaki kanonik sınıflandırması `modules/restaurant.sync/BOOTSTRAP-SCOPE.md`
ve (Faz 2'den sonra) `BootstrapSectionRegistry`'dedir.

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

### Kutunun HTTP yüzeyi derleme zamanında daraltılır

Bir ABP modülünü referanslamak onun **tüm** controller'larını map'ler. Shared modülü hem
şube uç noktalarını (vardiya, kasa, oturum güvenliği) hem kiracı/host yönetimini
(`TenantProfileAdmin`, `TenantDomain`, `Onboarding`, `OrganizationUnit`, `UserPassword`,
raporlar) taşıyordu; kutu ikisini birden alıyor, fazlalık çalışma zamanında bir beyaz
listeyle perdeleniyordu. Şube ağı güvenilir bir ağ değildir ve perdelemek kaldırmak değildir.

Bu yüzden Shared'ın HTTP yüzeyi **ikiye ayrıldı**:

| Proje | İçerik | Kimde |
| --- | --- | --- |
| `Restaurant.Shared.BranchBox.HttpApi` | Vardiya, kasa, şube operasyon durumu, şube bağlamı, PIN, oturum kilidi | Kutu **ve** bulut |
| `Restaurant.Shared.HttpApi` | Kiracı yönetimi, onboarding, şube ağacı, parola, denetim, raporlar | Yalnızca bulut |

Bulut host'u tek referansla ikisini de alır (`Shared.HttpApi` diğerine `DependsOn`); kutu
yalnızca kendi dilimini referanslar. Yönetim controller'ları artık kutunun **sürecine hiç
girmiyor**.

**REST-325 ile aynı ayrım Product ve Order'a genişletildi.** Beyaz liste önek bazlıydı ve
`/api/products` listede olduğu için altındaki 19 yazma fiili (ürün, varyant, fiyat, barkod,
şube uygunluğu) LAN'a açıktı; aynısı `/api/menus`, `/api/campaigns`, `/api/modifier-groups`,
`/api/order/tables`, `/api/shared/business-days/settings` ve `/api/shared/user-pin` için
geçerliydi. Bu uçların **hiçbiri `[SyncCommand]` taşımıyor**, yani kutuda yapılan yazma buluta
hiç gitmiyor ve iki veritabanı kalıcı olarak ayrışıyordu.

| Proje | İçerik | Kimde |
| --- | --- | --- |
| `Restaurant.Product.BranchBox.HttpApi` | Katalog OKUMA (ürün, kategori, departman, menü, kampanya, modifiye, ayar) | Kutu **ve** bulut |
| `Restaurant.Product.HttpApi` | Katalog yönetimi (`*AdminController`) | Yalnızca bulut |
| `Restaurant.Order.BranchBox.HttpApi` | Offline satış, masa okuma, aktarılan geçmişin raporları | Kutu **ve** bulut |
| `Restaurant.Order.HttpApi` | Masa tanımlama, sahiplik yönetimi | Yalnızca bulut |
| `Restaurant.Inventory.BranchBox.HttpApi` | Stok geçmişi ve rapor okuma; mal kabul, sayım, transfer, üretim, manuel hareket ve tedarikçi iadesi operasyonları | Kutu **ve** bulut |
| `Restaurant.Inventory.HttpApi` | Satınalma/tanım yönetimi, alerjen, ayar ve sipariş önerisi | Yalnızca bulut |
| `Restaurant.Recipe.BranchBox.HttpApi` | Reçete, sürüm ve maliyet OKUMA | Kutu **ve** bulut |
| `Restaurant.Recipe.HttpApi` | Reçete yönetimi, sürüm karşılaştırma | Yalnızca bulut |

Böylece **beş modülün de** yönetim yüzeyi kutunun sürecine hiç girmiyor. Inventory ve Recipe'te
daraltmanın değeri farklıdır: o uçlar zaten `ReadOnlyApiPrefixes` fiil kısıtıyla 404 dönüyordu,
yani davranış değişmedi — değişen, **korumanın çalışma zamanından derleme zamanına taşınması**.
Perdelemek kaldırmak değildir: bir önek yanlışlıkla `AllowedApiPrefixes`'e yazılsa ya da ara
katman kaldırılsa yüzey anında açılırdı. Ayrıca `AllergenController`,
`InventorySettingsController`, `OrderSuggestionController` ve `SupplierIngredientController`
hiçbir listede olmadığı için tek korumaları "map'lenmiş ama 404" idi; artık hiç map'lenmiyorlar.

**Ayrımın ekseni fiil değil, yüzeydir:** soru "okuma mı yazma mı" değil, *"bu uç şube LAN'ında
yayınlanabilir mi"*. Katalogda ikisi örtüşüyor (katalog bulut otoritesindedir, kutuda yalnız
okunur), ama `OrderController` baştan sona yazma olduğu hâlde kutu dilimindedir ve
`OrderReportController` baştan sona okuma olduğu hâlde aynı dilimdedir. Bulut dilimindeki sınıflar
`*AdminController` ekiyle işaretlenir (emsal: `OrderOwnershipAdminController`); ek bir yetki
seviyesi değil, **yüzey işaretidir** — route önekleri iki tarafta da aynıdır, istemci sözleşmesi
değişmez.

`ApiAllowListMiddleware` kaldırılmadı, ikinci savunma hattı olarak duruyor: tek bir `[HttpPost]`'un
yanlış projeye yazılması yüzeyi sessizce açar, ara katman o hatayı 404'e düşürür. Liste
**default-deny**'dir, yani arıza yönü "yeni yönetim uç noktası sızar" değil, "yeni satış uç
noktası sessizce 404 döner". İkincisi daha az tehlikeli ama daha sinsidir. Yeni savunma:
`BranchBoxRouteContract_Tests` kutunun **fiilî route tablosunu** okuyup yasaklı yazma ucu arar;
biri geri eklenirse CI kırılır.

**Kabul edilen bedel:** PIN mutasyonu kutuda yayınlanmıyor. PIN merkezde silinirse kimlik senkronu
yerel kaydı kaldırır, `RequirePinSetupMiddleware` 428 döner ve kullanıcı bağlantı dönene kadar
kutuda PIN belirleyemez. Alternatif, iki veritabanında farklı PIN'dir. Kutuda güvenli bir PIN
outbox komut akışı tasarlandığında (REST-328) yeniden değerlendirilecek.

### Kimlik

**Kutu kimliği:** her kutunun benzersiz kimliği vardır, provizyonda verilir;
tenant ve şube sınırı hem kutuda hem bulutta doğrulanır. Komutlar imzalı, süreli
ve tekrar oynatmaya karşı korumalıdır.

Kalıcı credential'ın tek kaynağı kurulum kökündeki `identity/branchbox-identity.json`
dosyasıdır; appsettings veya release dizininde ikinci bir kopya tutulmaz. Credential dosyada
ASP.NET Core Data Protection ile şifrelenir; Windows servisinde anahtarlar Local Machine DPAPI
ile korunur. Kimlik ve revoke durumu immutable release dizinlerinin dışında kaldığı için
güncelleme ve yeniden başlatma sırasında korunur.

**Her kutu bir kiracıya bağlıdır; host seviyesinde kutu yoktur.** Kutu, enrollment cevabındaki
tenant ve şube kimliğini kendi sabit yapılandırmasıyla karşılaştırır ve eşleşmezse credential'ı
kalıcılaştırmaz. `BranchBoxOptions.TenantId` nullable değildir, dolayısıyla kiracısız (host)
bir kutu bu karşılaştırmayı hiçbir zaman geçemez — böyle bir kutu enroll olmak yerine sessizce
`reprovision-required` durumuna düşer. Bu bilinçli bir kısıttır: kutu şubede çalışan bir
kiracı cihazıdır, host yönetim yüzeyi değildir.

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

### Yapılandırma kutuya AYNA olarak iner (REST-326)

Ayarlar, feature değerleri ve şube politikaları yalnız başlangıç paketinde taşınıyordu;
`BootstrapOrchestrator` aktivasyondan sonra hiç koşmadığı için **aktif bir kutuya merkezî
ayar değişikliğinin ulaşmasının hiçbir yolu yoktu**. Sürekli bir kanal eklendi
(`/api/sync/configuration`, kutu çeker).

Kanal **delta değil ayna** taşır ve bu bilinçli bir karardır: ABP bir ayarı varsayılan
değerine döndürdüğünde **satırı siler**, yani "değişti" sinyali üretecek kayıt geride
kalmaz; ayrıca `Setting`/`FeatureValue` güvenilir bir değişiklik damgası taşımaz. Zaman
damgasına dayalı bir delta tam da "ayar sıfırlandı" durumunu kaçırırdı. Yapılandırma kümesi
küçük olduğu için tamamını taşımanın bedeli yok — karşılığında tombstone, sıra numarası,
boşluk algılama ve full-resync mekanizmalarının **hiçbiri gerekmiyor: her snapshot zaten tam
kurtarmadır.** Sürüm kimliği bir damga değil, içeriğin SHA-256 **özetidir**; kutu özeti
gönderir, bulut aynısını hesaplarsa gövde hiç taşınmaz.

Kapsam listesi başlangıç paketiyle **ortak tek bir sabittir**
(`ConfigurationSyncConsts.SettingNamePrefixes`); ayrışsalardı aktivasyondan sonraki ilk
senkron, paketle gelmiş bir ayarı "fazlalık" sayıp silerdi.

Özellik bayrağı (`SyncSettings.ConfigurationSyncEnabled`, varsayılan **kapalı**) **bulutta**
değerlendirilir. Kutuda değerlendirilseydi kilitlenirdi: bayrağın kendisi de bir kiracı
ayarıdır, yani kanalı açmak için kanalın çalışıyor olması gerekirdi.

Uygulama `ISettingManager`/`IFeatureManager` üzerinden yapılır, repository ile değil: ABP
ayarları dağıtık önbellekten okuyor ve satırı doğrudan yazmak veritabanını doğru, kutunun
**davranışını** eski bırakırdı. Ayrıntı: `modules/restaurant.sync/CONFIGURATION-SYNC.md`.

### Reçete ve tanım kutuya sürekli TAM AYNA olarak iner (REST-327)

Aktif kutunun hammadde tanımı, birim/dönüşüm/alerjen bilgisi, uygulanabilir reçete ilişkileri
ve bütün `RecipeVersion` geçmişi ayrı `/api/sync/definitions` kanalından iner. Kanal,
bootstrap'ın EF-metadata satır biçimini yeniden kullanır; 512 KiB parçalar, snapshot SHA-256
özeti ve devam çağrısındaki beklenen özet ile kaynak değişimini algılar. Tüm parçalar ve özet
doğrulanmadan hiçbir şey uygulanmaz; tanım/reçete aynası ile watermark aynı transaction'dadır.
Tam ayna her başarılı turu full-resync yaptığı için ayrıca tombstone/change-feed tablosu
kurulmadı.

Stok bakiyesi ve hareketleri bu kanalın dışında, şubenin tek-yazar alanında kalır. Product'ın
modifier/bileşen bağları REST-325 katalog snapshot'ındadır; bu tablolara ikinci bir writer
kurulması reddedildi ve sürekli katalog değişiklik akışı REST-328'e bırakıldı.

Açık siparişin stok sonucu reçete değişiminden etkilenmez: Inventory, satır ekleme yerel
olayında kullanılan reçete sürümleriyle modifier uygulanmış nihai tüketimi
`OrderLineConsumptionPlan` olarak dondurur. Üretim ve tüketim ayrı, varsayılan kapalı
`Inventory.CaptureFrozenConsumptionPlans` / `Inventory.UseFrozenConsumptionPlans`
ayarlarıyla iki aşamada açılır; eksik planda güncel reçeteye sessiz dönüş yoktur.
Cross-module backfill yerine rollout öncesi eski açık satırların boşalması beklenir.
Ayrıntı: `modules/restaurant.sync/DEFINITION-SYNC.md`.

### Katalog ve kimlik deltaları transactional change-feed'dir (REST-328)

Katalog ve kimlikte `LastModificationTime` taraması kalıcı ana yol olmaktan çıkarıldı. Bulut
`WebDbContext`, ilgili iş yazımıyla aynı transaction'a payload'sız `SyncChangeOutbox` sinyali
ekler; böylece ABP identity ve doğrudan repository yolları AppService'e manuel çağrı eklemeye
bağlı kalmaz. Worker sinyali kutu şubelerine fan-out eder ve tenant + OU + kanal başına kalıcı,
monoton sequence üretir. Kutuda projection uygulaması, kalıcı inbox ve cursor aynı
transaction'dadır; tekrar no-op, boşluk/retention aşımı/farklı nesil tam snapshot'tır.

Outbox gövde ve sır taşımaz; PIN/PIN hash/credential yalnız doğrulanmış snapshot yanıtında yer
alır ve auditing dışındadır. Mevcut tenant'lar deterministik bir baseline reset sinyaliyle
idempotent backfill edilir. Retention yalnız aktif kutuların tamamının onayladığı, en az 30
günlük satırları siler. Katalog ve kimlik bayrakları ayrı ve varsayılan kapalıdır; legacy
timestamp yolu rollout/rollback için korunur. Yapılandırma ve reçete/tanım kanalları tam ayna
olarak kalır. Ayrıntı: `modules/restaurant.sync/CHANGE-FEED.md`.

### Kanal sağlığı ayrı projeksiyondur; durum okuma anında hesaplanır (REST-330)

Heartbeat v2 (`ProtocolVersion = 2`) sekiz sabit kanal için kompakt olgu taşır (uygulanan
sürüm/sıra/nesil, deneme/başarı, kod + maskelenmiş kısa özet + korelasyon kimliği, bekleyen /
dead-letter, yetenek sürümü). Düz alanlar geçiş boyunca ayrıca gönderilir; raporsuz heartbeat
düz alanlardan türetilir. Bulut kutu + kanal başına tek satır (`BranchBoxChannelHealth`) ve
koşul değişince sınırlı bir geçmiş tutar; `BranchBox` aggregate'ına kolon eklenmez.

**Durum saklanmaz:** hedef ilerledikçe ve süre geçtikçe saklanan durum bayatlardı; tek
değerlendirici (`Unknown → Blocked → Failed → Stale → CatchingUp → Healthy`) okuma anında hedef
ve eşikle çalışır. **Hedefe kutudan güvenilmez:** feed kanallarında hedef şubenin akış satırından
(son sıra, nesil, retention) okunur; ayna kanallarda (yapılandırma, tanım) hedef, bulutun kutuya
**sunduğu** özettir ve sunum anında projeksiyona yazılır — okuma anında yeniden hesaplamak her
ekran açılışında bütün reçeteleri dışa aktarmak olurdu. Bedeli: kutu yoklamadığı sürece hedef
en son sunulan özettir; bu aralığı bayatlık eşiği kapatır. **Saat:** bayatlık bulutun alım
zamanı ve kutunun kendi iki okumasının farkı (yaş) ile ölçülür; kutunun mutlak zamanı tek
başına alarm üretmez. Görünüm kiracıda varsayılan kapalıdır (`Devices.ChannelHealth.Enabled`);
yazma ve backfill her durumda yapılır, host görünümü bayraktan bağımsızdır. Yazılım rollout ve
sertifika kanalları REST-331'in hedef sözleşmesine kadar yetenek sürümü 0 ile `Unknown` kalır.

### Kutu kimliği iptali (revoke)

Kutu provizyonda buluttan bir kimlik alır. **Revoke**, bu kimliğin bulut tarafında iptal
edilmesidir: kutu artık heartbeat gönderemez, senkron yapamaz, katalog güncellemesi
alamaz. Sebebi kutunun çalınması, şubenin kapanması, arızalı kutunun değiştirilmesi ya
da yanlış şubeye kurulmuş bir kutunun fark edilmesi olabilir.

**Revoke ile çevrimdışı olmak aynı şey değildir** ve kutu ikisini karıştırmaz.
Çevrimdışı olmak normal ve beklenen durumdur ("buluta ulaşamıyorum"); revoke bilinçli
bir karardır ("bulut beni tanımıyor"). İkisi farklı tepki doğurur.

**Karar:** ayrı bir Shift aggregate'i olmadığı için sınır `BusinessDay`'dir. Revoke haberi
kutuya ulaştığında kutu **açık iş gününü, siparişleri ve kasa oturumlarını tamamlayabilir;
iş günü kapandıktan sonra yenisini açamaz.** Bu kontrol AppService'te değil
`BusinessDayManager`'ın çağırdığı host politikasıyla uygulanır.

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

**Zaman damgasını kutu vurur.** İşletim sistemi NTP'sine ek olarak kutu, kimliği doğrulanmış
HTTPS heartbeat cevabındaki bulut saatini gidiş-dönüş süresinin yarısıyla düzelterek yerel bir
ankor kurar; satış zamanını bu ankordan monoton sayaçla ilerletir. İşletim sistemi saati geri
alınırsa uygulama zamanı geri gitmez, olay sayacı/log/health uyarısı üretir. Bu davranış kontrollü
dağıtım için varsayılan kapalıdır. Terminaller kimliklerini ve UTC saatlerini LAN istek başlıklarında
bildirir; kutu sapmayı saklar ve merkeze uyarı sayısını taşır fakat satış akışını durdurmaz.

Offline açılan iş gününün `BusinessDate` değeri replay sonucundan korunur; uzun kesinti sonrası
buluta ulaşma zamanı iş gününü veya kasa oturumunu geçmişe dönük değiştirmez. Senkron inbox kaydı
hem kutunun `OccurredAt` değerini hem ilk bulut varış zamanını ayrı tutar (REST-301).

### Cihaz ve komut tablolarının yeri

`BranchBox`, `HardwareTerminal`, `Device` ve `DeviceCommand` **`restaurant.device`
modülüne** aittir ama tabloları **ortak şemada** (`Restaurant.Persistence`) durur;
kutuya özel ikinci bir DbContext veya migration seti açılmaz. Kayıt tabloları
(kutu/terminal/cihaz) zaten buluta aittir; `DeviceCommand` kuyruğu ise yalnızca kutuda
dolar ve bulut veritabanında boş kalır.

Modül ayrımının sebebi kapsam: bunlar önce hız için `restaurant.shared`'a konmuştu, ama
orada vardiya, kasa, PIN ve oturum kilidiyle aynı çuvala düşüyorlardı. Ayrı modül,
REST-283'ün (PrintJob kuyruğu) `shared`'ı daha da şişirmesini önler.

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

### Güncelleme ve rollback (REST-309 / REST-318)

BranchBox release'i kendi dosyalarını değiştirmez. Windows Service olarak sabit bir
`Restaurant.BranchBox.Bootstrapper` çalışır; aktif sürümü kurulum kökündeki atomik
`active-release.json` pointer'ından okuyup child process olarak başlatır. Servis kapanırken
child'a kullanıcı-scope named pipe üzerinden zarif kapanış sinyali gönderir; süre aşılırsa
process ağacını sonlandırır.

Kurulum yerleşimi sürümden bağımsız veri ile immutable release'leri ayırır:

```
releases/<version>/
tools/bootstrapper/
tools/updater/
data/
identity/
config/appsettings.json
config/update-keys/<keyId>.pem
state/update-state.json
state/update-maintenance.json
backups/
active-release.json
```

Release ZIP'i RSA-PSS/SHA-256 imzalı `manifest.json`, ham `manifest.sig` ve `payload/`
içerir. Manifest; paket/runtime sürümünü, desteklenen mevcut sürüm aralığını, payload
hash'ini, hedef EF migration kimliğini, rollback yapılabilen şemaları, yayın zamanını ve
anahtar kimliğini taşır. Özel anahtar yalnız release hattındadır; kutudaki Local Service
hesabının public key, config, tools, release ve aktif pointer'a yazma yetkisi yoktur.

Updater durumları atomik bir journal'da kalıcıdır:
`Downloaded → Verified → Staged → BackedUp → Migrated → Activated → Healthy`.
Her adım yeniden çalıştırılabilir. İmza her yeniden girişte ve servis durdurulmadan önce
doğrulanır. Sonra servis durdurulur, açık kasa olmadığı doğrulanır, SQL Server yedeği
`CHECKSUM` ile alınır ve `RESTORE VERIFYONLY` ile sınanır. Ortak
`Restaurant.Persistence` migrator'ı hedef migration kimliğine kadar çalışır. Yeni sürüm
health kontrolünden geçmezse pointer ve veritabanı yedeği geri alınır; EF `Down()` üretim
rollback mekanizması değildir.

BranchBox, updater ve sabit bootstrapper `win-x64` için **self-contained** yayınlanır; temiz
Windows kurulumunda ayrıca .NET runtime önkoşulu aranmaz. Paket hattı yalnız publish seçeneğine
güvenmez, her üç çıktıda `hostfxr.dll`, `hostpolicy.dll` ve `coreclr.dll` bulunduğunu doğrular.

Updater servisi durdurmadan hemen önce atomik `state/update-maintenance.json` işareti yazar.
Bootstrapper bu işaret varken, makine yeniden başlasa bile hiçbir release'i çalıştırmaz. İşaret
yalnız aktif pointer güvenli sürümü gösterdikten sonra kaldırılır. Böylece özellikle `Migrated`
fazındaki güç kaybında eski binary yeni şemayla açılmaz. Aynı `apply` komutu journal'dan devam
eder; `Verified`, `Staged`, `BackedUp`, `Migrated` ve `Activated` sınırları tatbikat amacıyla
deterministik olarak duraklatılabilir.

Sağlıklı `N → N+1` sonrasında normal paket sürüm kontrolünü delmeden çalışan ayrı `rollback`
komutu yalnız journal'daki **hemen önceki** release'e döner. Veritabanı şeması değiştiyse doğrulanmış
yedeği geri yükler, pointer'ı atomik değiştirir, servisi başlatır ve health kontrolü yapar. Rollback
fazları da kalıcıdır; pointer yazıldıktan sonra journal yazımı kesilirse diskteki pointer güvenli
ilerleme kanıtı olarak kabul edilir. Rollback health kontrolü geçmezse bakım işareti kalır ve servis
operatör müdahalesine kadar kapalı tutulur.

Minimum sync protokolünü manifest taşır fakat enforcement burada yapılmaz; rollout/minimum
sürüm politikası REST-304/REST-299 senkron entegrasyonunun sorumluluğudur.

### Filo yazılım rollout'u (REST-331)

Bulut kutuya komut itmez; kutunun **hedef durumunu** (`BranchBoxDesiredState`, kutu başına tek
satır, monoton `Sequence`) tutar ve kutu onu kimlik doğrulamalı çeker. Aynı teslimatın tekrarı,
eski bir yanıtın yeniden oynatılması ya da geri çekilmiş hedefin geç gelen raporu sıra sayesinde
etkisizdir. Hedef, halka açıldığında satıra **yazılır** (okuma anında hesaplanmaz): kimin neyi
hangi sırayla aldığı denetlenebilir kalmalı ve plan durunca kuruluma başlamamış kutular tek tek
geri çekilebilmeli.

Dağıtım `Canary → Early → General` halkalarıyla ilerler; ilerletme host kararıdır, **durdurma
otomatiktir** (açık halkalarda başarısızlık oranı eşiğe ulaşınca sonraki halka açılmaz, bekleyen
hedefler geri çekilir; kuruluma başlamış kutuya dokunulmaz). Doğrudan kutu ataması planlardan
önce gelir. Kapsamı çakışan iki açık plan olamaz. Sürüm geri çekmek otomatik eski sürüme dönüş
değildir. Sürüm yalnız bulutta **imzası ve payload hash'i doğrulanmış** paketten kaydedilir;
doğrulama updater'la aynı koddur (`Restaurant.Device.Packaging`, ABP'siz) — iki kopya zamanla
farklı paketleri kabul ederdi. Bulut paketi imzalamaz; özel anahtar release hattında kalır.

Kutu servisi `LocalService`'tir ve kendi güncellemesini uygulayamaz (release/pointer/servis/DB
yetkisi yok). Uygulama ayrı, küçük, ağa açılmayan yetkili bir `UpdateAgent` servisinin işidir;
kutu yalnız paketi indirip istek bırakır, agent imzayı **kendisi baştan doğrular**. Sertifikada
özel anahtar kutuda üretilir, buluta yalnız CSR gider; sertifika kutu başına ad alır ve bulut
alan adlarından ayrı bir alt bölgededir (ortak wildcard reddedildi: çalınan tek kutu bütün
kiracı alan adlarını taklit edebilirdi).

**Kutu hazırlar, agent kurar (Faz 2).** Kutu hedefi kiracı bayrağı
(`Devices.Rollout.Enabled`, varsayılan kapalı) açıkken çeker; kapsam istekten değil kutu
kaydından çözülür. Paketi yalnız GÜNCEL hedefi olan sürüm için, sır başlıkta ve aralık
isteğiyle (kesilen indirme kaldığı yerden sürer) indirir; ZIP özetini, imzayı ve çalışan
sürümden yükseltilebilirliği doğrular, `data/rollout/apply-request.json` isteğini bırakır.
Cevabın 24 saatlik geçerliliği vardır: süresi geçmiş hedefle kurulum başlatılmaz (günlerce
çevrimdışı kalan kutu o arada geri çekilmiş sürümü kurmasın). İstek/sonuç dosyalarının
sözleşmesi ABP'siz paket kütüphanesindedir; agent isteğe güvenmez, her şeyi yeniden doğrular.
Hedef sürüm çalışıyorsa güncelleme sonuçlanmış sayılır (agent sağlıksız sürümü geri alır).
Yazılım kanalı REST-330 heartbeat'inde gerçek olgu bildirir; hedef, bulutun sunduğu sürümdür.

**UpdateAgent (Faz 3).** Ayrı `Restaurant BranchBox UpdateAgent` servisi (LocalSystem, ağa kapalı,
`tools/update-agent`). İsteğe güvenmez: paket adını yalnız dosya adı olarak kabul eder, paketi
KENDİ dizinine (`state/update-agent`, kutuya salt okunur) kopyalar ve özet, imza (kendi
`config/update-keys`'i), sürüm ve aktif release'e göre yükseltilebilirliği o kopya üzerinde
doğrular — doğrulamadan sonra kutunun dosyayı değiştirmesi (TOCTOU) etkisizdir. Kurulum yalnız
bakım penceresinde (kiracı saat dilimi; başlangıç = bitiş kapalı sayılır), güvenlik zorunlu
sürümde ya da son tarih geçince başlar; açık kasa kontrolü updater'dadır ve hiçbir koşulda
delinmez. Güvenlik bayrağı istekten okunduğu için ele geçirilmiş kutu onu açabilir; en fazla
imzalı ve uyumlu bir paketi pencere dışında kurdurur. Süresi geçmiş istek başlatılmaz; kurulum
yarıda kalmışsa (journal `Applying`) pencere ve istek beklenmeden sürdürülür. Updater çıkış
kodları sözleşmedir (`UpdaterExitCodes`): **0** sağlıklı, **3** açık kasa yüzünden ertelendi (servis
durdurulduktan sonra yakalanıp eski sürüme dönülse bile), **4** başarısız ve geri alındı, **1**
başarısız ve güvenli dönüş yok. Erteleme arıza sayılmaz; aksi hâlde kasası açık her kutu
dağıtım planını durdururdu.

**Asgari güvenli sürüm ve kendini güncelleyemeyen kutu (Faz 5).** Asgari güvenli sürüm ayrı bir
ayar değildir: güvenlik açısından zorunlu işaretli, geri çekilmemiş en yüksek sürümdür. Altındaki
kutunun **senkronu kesilmez** (satış replay'i ve veri çekme sürer — 2026-09-18 kullanıcı kararı;
veri çekmeyi ya da her şeyi kesmek reddedildi); bulut ona `Security` kaynaklı, bakım penceresini
beklemeyen bir hedef atar. Hedef asgari sürümün kendisidir, uyumsuzsa asgarinin üstündeki en düşük
uyumlu sürüm — canary'deki en yeni sürüm değil. Güvenlik hedefi doğrudan atamayı ve planı geçer;
yalnız daha yeni bir sürüm onu geçebilir. Atama sürüm zorunlu işaretlendiğinde/yüklendiğinde
filo taramasıyla, ayrıca kutu hedef çekerken yapılır (tarama sırasında çevrimdışı olan kutu da
yakalanır). Kendini güncelleyebilme REST-330 kanal projeksiyonundan okunur (yazılım kanalı yetenek
1+); REST-331 öncesi kutuya ne plan ne atama hedef yazar, doğrudan atama güvenli hatayla reddedilir
ve kutu uyum raporunda "elle kurulmalı" görünür (kabul kriteri 8).

#### Kutu LAN sertifikası (REST-331 Faz 4)

- **Anahtar kutuda doğar, buluta yalnız CSR gider.** Kutu ECDSA P-256 anahtar üretir
  (`identity/lan-cert/`), bulut ACME DNS-01 ile sertifikayı alır. Kutuda ACME istemcisi ve DNS
  belirteci yoktur; bulutta özel anahtar yoktur. Paylaşılan wildcard reddedildi: tek kutudan sızan
  anahtar bütün filonun adını taşırdı.
- **Ad opaktır ve ayrı bölgededir:** `b-{SHA256(kutuId)[0..12]}.{BranchBox:Certificates:Zone}`.
  Sertifikadaki her ad Certificate Transparency'de yayımlanır; kiracı/şube adı taşıyan etiket
  müşteri listesini açardı ve yeniden adlandırmada sertifika değişirdi. Cloudflare belirteci
  yalnız kutu bölgesine yetkili olmalı.
- **Bulutta kutu başına tek satır** (`BranchBoxLanCertificate`): talep kuyruğu + posta kutusu.
  Farklı anahtarlı yeni CSR eskinin yerine geçer ("tek aktif talep" yapısal). Verme iş biriminin
  DIŞINDA yapılır (kirala → otoriteye git → sonucu yaz); kira çok örnekli bulutta çift vermeyi
  `ConcurrencyStamp` ile engeller. Otoritenin adı/CSR'ı reddetmesi kalıcı, ağ/DNS/hız sınırı geçici.
- **ACME istemcisi kendi yazımımız** (`Restaurant.Device.Certificates`, yalnız Web referanslar):
  Certes bilinen açıklı `Portable.BouncyCastle`'a bağlı; gereken alt küme (ES256 JWS + altı uç)
  `System.Security.Cryptography` ile küçük ve imza/nonce/TXT değerini bağımsız doğrulayan sahte
  sunucuyla uçtan uca test ediliyor. Varsayılan dizin Let's Encrypt STAGING'dir.
- **Kutuda etkinleştirmeden önce üç bağımsız denetim:** anahtar eşleşmesi, güvenilir köke zincir +
  ad + süre, loopback'te gerçek TLS el sıkışması. Etkinleştirme dizin değişimidir
  (`staging → current`, eski `current → previous`); sağlayıcı sırası `current → previous → elle
  kurulmuş yol`. Kanal açılınca kutu yönetilen (opak) ada GEÇER — terminaller yeni adı kullanmalı.
- Varsayılan kapalı: kiracı ayarı `Devices.Certificates.Enabled` ve bulutta `Zone` + ACME hesap
  anahtarı + Cloudflare belirteci. Kanal hedefi verilen son parmak izi; kutu sunduğunu bildirir.

### Açık maddeler

- **Ödeme adaptörü sözleşmesi** — Token/Beko X30 TR'nin yerel yolu üreticiden
  yazılı teyit bekliyor (REST-280). Kesintide kart, cihazda manuel tutar
  girişiyle alınır; bu yol entegrasyon gerektirmez.
- **Kutunun kapattığı günün raporu kanonik mi?** Gün kapanışı raporu üretir
  (`BusinessDayAppService.CloseAsync` → `DayEndReportGenerator`) ve gün kapatma
  offline kapsamın içindedir; yani kutu kesintide de rapor üretir. Generator tek
  şube kapsamında çalışır ve kutu şubenin tek yazma otoritesidir, dolayısıyla veri
  normalde tamdır. **Tek boşluk:** kesinti sırasında şubeye kutudan başka bir
  yoldan (paket/online kanal buluta yazarak) sipariş düşerse, kutunun ürettiği
  rapor o ciroyu göremez. Senkron döndüğünde hangi kaydın kanonik olduğu
  kararlaştırılmamıştır. Bu, REST-277'nin (senkron) kapsamını da belirler.
  Uç noktayı kutuda kapatmak yanlış raporu düzeltmez, yalnızca gizler — bu yüzden
  beyaz liste kararı değil, senkron kararıdır. Türev karar: `regenerate`
  okuma/dışa aktarmadan ayrı bir yetkidir; kutuda açık olursa senkron sonrası
  bulutta tamamlanmış raporu yerel veriyle yeniden hesaplayıp ezebilir.

## Karar günlüğü

| Tarih | Karar | Durum |
| --- | --- | --- |
| — | Ayrı `HttpApi.Host` **yok**; React ilerledikçe Razor Pages strangler-fig ile sökülüyor | Kabul → 2026-09-27'de tamamlandı |
| — | Kiracı adresleme: slug'lı subdomain + doğrulanmış özel alan adı, iki katmanlı resolver (REST-235) | Kabul |
| — | React `/app` altında same-origin; OIDC/token sökülüp çerez auth'a geçiş (FED-155) | Kabul |
| — | Dev sertifikası: `*.localhost` wildcard **reddedildi** (Chromium `ERR_CERT_COMMON_NAME_INVALID`); açık SAN listesi + PEM (FED-163) | Kabul |
| — | Onboarding: davranış değiştiren → Setting, kiracı olgusu → `TenantProfile` entity (REST-266) | Kabul |
| — | Şube kutusu: Site Controller seçildi, Electron **reddedildi** (REST-276, REST-293) | Kabul |
| 2026-08-30 | Mimari kararların kanonik kaydı bu dosya; codebase-memory ADR'si yalnızca ayna | Kabul |
| 2026-09-03 | Offline kapsamı **yalnızca satış**; raporlama/gün sonu/yönetim bağlantı ister (REST-280) | **Revize → 2026-09-09 (REST-319)** |
| 2026-09-03 | Kesintide giriş: **PIN kutuda yerel doğrulanır**, parola hash'i replike **edilmez** (REST-277) | Kabul |
| 2026-09-03 | LAN HTTPS: public DNS + Let's Encrypt, sertifikayı bulut yeniler kutuya iner; iç CA ve hosts **reddedildi** (REST-307) | Kabul |
| 2026-09-03 | Kesintide kart ödemesi cihazda **manuel tutar girişiyle** alınır; offline vaadi ÖKC entegrasyonuna bağlı değil (REST-280) | Kabul |
| 2026-09-03 | Yeni ekranlar yalnızca React'te; Razor'a yeni form eklenmez, arayüz işleri FED projesinde açılır (FED-177, FED-178) | Kabul |
| 2026-09-27 | Razor iş ekranları, menü/toolbar katkıları ve ayar sekmeleri söküldü; yalnız `Pages/Account` kaldı, `/` → `/app` yönlendirilir. ABP modül UI paketleri (`Identity/TenantManagement/SettingManagement/...Web`) ayrı aşamada sökülecek | Kabul |
| 2026-09-03 | Revoke edilen kutu **açık vardiyayı tamamlar, sonra yeniden açılmaz**; acil durum için ayrı anında kilit (REST-281) | Kabul |
| 2026-09-03 | Kutu/terminal/cihaz ve `DeviceCommand` tabloları **ortak şemada**; kutuya özel ikinci migration seti yok (REST-281) | Kabul |
| 2026-09-04 | Depo düzeni: `apps/` + `modules/` + `persistence/`; kökte `shared/` **yok** (`modules/restaurant.shared` ile ad çakışıyordu), testler modülün/uygulamanın yanında | Kabul |
| 2026-09-04 | Persistence namespace'i `Restaurant.Persistence.*`; EF migration'ları assembly + `[Migration]` üzerinden bulduğu için taşıma geçmişi etkilemez | Kabul |
| 2026-09-04 | "SiteController" adı **terk edildi** (ASP.NET `Controller`'ıyla çakışıyordu); host `Restaurant.BranchBox`, entity `BranchBox`; tablolar `Devices_` ön ekine RENAME ile taşındı, DROP/CREATE reddedildi | Kabul |
| 2026-09-04 | Cihaz/kutu varlıkları ayrı `restaurant.device` modülüne alındı; `restaurant.shared`'ın çöplüğe dönmesi REST-283 öncesi durduruldu | Kabul |
| 2026-09-04 | Modül adlandırması: klasör/proje **tekil**, namespace entity adıyla çakışıyorsa **çoğul** (`restaurant.device` → `Restaurant.Device.*` → `Restaurant.Devices`) | Kabul |
| 2026-09-04 | Kutunun HTTP yüzeyi **derleme zamanında** daraltılır (`Restaurant.Shared.BranchBox.HttpApi`); beyaz liste ikinci savunma hattı olarak kalır (REST-281) | Kabul |
| 2026-09-04 | Cihaz adaptör sözleşmeleri ve simülatör, kutu host'undan ayrı `Restaurant.Device.BranchBox` projesine alındı; bulut host'u referanslamaz | Kabul |
| 2026-09-04 | Cihaz **çalışma zamanı** (worker, adaptör çözümleme, tekrar politikası) da aynı projede; bulutta hiç çalışmayacak bir arka plan döngüsü yüklenmez (REST-310) | Kabul |
| 2026-09-04 | Cihaz komutunun tekrar politikası **komut türüne** bağlıdır ve tek bir tabloda durur (`DeviceCommandRetryPolicy`): ödemede `Failed` ve `TimedOut` otomatik tekrar edilmez, doğrudan dead-letter/mutabakat (REST-310) | Kabul |
| 2026-09-04 | Siparişte tek-yazar otoritesi `OwnerOrganizationUnitId` ile tutulur: `null` bulut, değer şube OU'sudur; her devir `OwnershipVersion` fencing değerini artırır. BranchBox request-scope otoriteyi `AsyncLocal` bağlamına yazar, bulut replay'i aynı bağlamı şube kimliğiyle geçici değiştirir. Kapalı siparişin buluta dönüşü yalnız başarılı replay ile aynı transaction'da yapılır (REST-295/299) | Kabul |
| 2026-09-05 | BranchBox güncellemesi imzalı manifest + immutable yan yana release + sabit bootstrapper + atomik pointer ile yapılır; migration öncesi doğrulanmış SQL yedeği alınır, health hatasında pointer ve DB birlikte geri döner. Veri/config/identity release dışında kalır (REST-309) | Kabul |
| 2026-09-05 | Kutu, LAN sertifikasını **her TLS el sıkışmasında dosyadan** okur (`ServerCertificateSelector`), sabit yüklemez: sertifika bulutta yenilenip dosya olarak indiği için sabit yükleme, yenilemenin ancak servis yeniden başlatılınca etkili olması demekti. Sertifika yoksa süreç **ayakta kalır**, TLS veremez — açılışta patlamak kilitlenme üretirdi (sertifikayı indirecek senkron ancak kutu çalışıyorken çalışır). Bozuk/yarım inen dosya çalışan sertifikayı düşürmez. Durum health'te: yok/yakında bitiyor → degraded, süresi dolmuş → unhealthy (REST-307) | Kabul |
| 2026-09-05 | Sipariş numarası **şube + terminal + gün sayacından** üretilir (`OR-{Şube}-{Terminal}-{Tarih}-{Sıra}`, şablon Setting'de). Rastgele son ek kaldırıldı: numarada saat bileşeni yoktu ve bir şubenin o günkü tüm siparişleri 65.536'lık tek havuzu paylaşıyordu — günde 200 siparişte çakışma olasılığı %26 ve çakışma sipariş açılmasını engelliyordu (REST-308). Terminal boyutu offline'ın önkoşulu: kutudaki iki terminal merkezî sayaca ulaşmadan, birbirini beklemeden numara üretir. Bulutta terminal yok; segment `C` olur ve `TerminalId` null tek sayaç satırında toplanır (REST-294) | Kabul |
| 2026-09-05 | Paket doğrulama anahtarı, manifestin bildirdiği `SigningKeyId`'den SEÇİLİR (`config/update-keys/<keyId>.pem`); dizinin kendisi beyaz listedir, ayrı bir kabul listesi tutulmaz. Tek sabit anahtar + "beklenen keyId" modeli rotasyonu kilitlerdi: kutuyu yeni anahtara geçirmek için yeni anahtarla imzalı paket gerekir, ama kutu onu henüz tanımıyordur. Anahtar seçimi doğrulanmamış manifestten yapılır ve bu güvenlidir — kimliği değiştiren ya tanımsız anahtara işaret eder ya imzası tutmaz (REST-309) | Kabul |
| 2026-09-05 | Güncellemenin reddedilme sebepleri servis DURDURULMADAN önce yoklanır (imza/hash, sürüm aralığı, rollback kabiliyeti ve **açık kasa oturumu**); durdurmadan sonra yalnızca yarış payı olan kontroller tekrarlanır. Reddedilecek bir güncelleme uğruna şubenin satışı kesilmez. Health probe loopback'te sertifika doğrulamasını atlar — kutunun sertifikası kendi DNS adına verilir, `127.0.0.1` ile tanım gereği uyuşmaz ve uyuşmazlığı "sağlıksız" okumak SAĞLIKLI sürümü rollback ederdi; loopback dışında doğrulama tam uygulanır (REST-309) | Kabul |
| 2026-09-05 | Şube-bulut senkronu kendi modülünde (`restaurant.sync`): katalog Product'ta, masa Order'da, kutu kimliği Device'ta olduğu için senkron doğası gereği modüller üstü. `restaurant.shared`'a koymak onu tekrar çöplüğe çevirirdi, `restaurant.device` ise donanım alanı (REST-296) | Kabul |
| 2026-09-05 | Katalog deltası `LastModificationTime`'a dayanır (`CreationTime`'a düşerek); ayrı bir değişiklik defteri kurulmadı. Bedeli kabul edildi: aynı tick ve saat sıçraması riskleri **örtüşme penceresi** (5 sn geriye alınmış sorgu) ile karşılanır, sürüm damgası yalnızca sunucu saatinden üretilir (REST-296) | Kabul |
| 2026-09-05 | Tek-yazar otoritesi vardiya ve iş gününe de genişletildi: `CashSession` ve `BusinessDay` de şube-yazarlıdır (`BranchOwnedAggregateRoot`). Sahiplik **açılışta** alınır, kontrol AppService'te değil **domain manager'ında** yapılır (kutunun senkron replay'i manager'ı doğrudan çağırır). Sipariş aksine **manuel devir yoktur**: vardiya/gün şubede açılıp şubede kapanır, merkezin devralması diye bir akış yok — olsaydı kutu ağdan kopukken merkez şubenin kasasını devralabilirdi (REST-295) | Kabul |
| 2026-09-05 | Sipariş, açıldığı andaki katalog sürümüyle **bir kez** damgalanır (`Order.CatalogVersion`); bulutta `null`'dır çünkü bulut kataloğun kaynağıdır. Sürümü Order'ın tanımladığı `ICatalogVersionProvider` dikişi verir — Order senkronu tanımaz, kutu varsayılanı kendi sağlayıcısıyla değiştirir. Merkezde pasifleşen ürün yeni satıra eklenemez ama açık adisyondaki satır korunur; satır detayı soft-delete filtresi KAPALI okunur, yoksa kaldırılan ürünün satırı okunamaz hâle gelirdi (REST-296) | Kabul |
| 2026-09-05 | Kutuya inen aggregate'lerin **owned koleksiyonları birleştirilmez, bütün olarak yenilenir** (kampanyanın varyant/kategori/menü bağları, menünün kanal listesi). İlişki satırlarının kimliği bulutta ve kutuda farklıdır — audit taşımadıkları için eşleştirilemezler; kök zaten bütün olarak geldiğinden doğru olan çocukları da bütün olarak değiştirmektir. Menü/kampanyanın şube listesi snapshot'ta taşınmaz, kutu onu kendi şubesiyle doldurur: boş bırakmak "tüm şubelerde geçerli" demek olurdu ve bulutun kararını sessizce genişletirdi (REST-296) | Kabul |
| 2026-09-05 | BranchBox credential'ının tek kaynağı release dışındaki DPAPI korumalı `identity/branchbox-identity.json` dosyasıdır. Enrollment cevabındaki tenant/OU yerel sabit kapsamla eşleşmeden credential kabul edilmez. Revoke kalıcıdır ve ayrı Shift modeli olmadığı için sınır `BusinessDay`'dir: açık gün kapanabilir, yenisi açılamaz (REST-317) | Kabul |
| 2026-09-05 | BranchBox, updater ve bootstrapper self-contained yayınlanır. Güncelleme boyunca kalıcı bakım işareti bootstrapper başlangıcını engeller; kesilen faz aynı komutla devam eder. Sağlıklı güncelleme yalnız journal'daki hemen önceki release'e ayrı `rollback` komutuyla, DB yedeği + atomik pointer + health zinciri korunarak geri alınır (REST-318) | Kabul |
| 2026-09-05 | **Katalog kutuda salt kopyadır**: buluttan inen snapshot domain metotlarından değil EF seviyesinden (alan alan `CurrentValues.SetValues`) yazılır. Invariant'lar bulutta zorlanır; kutuda ikinci kez zorlamak, merkezde geçerli sayılmış bir kaydın şubede sessizce reddedilip eski fiyatla satılmasına yol açardı. Silinen kayıt fiziksel olarak kaldırılmaz, `IsDeleted` işaretlenir — açık adisyondaki satır bozulmasın (REST-296) | Kabul |
| 2026-09-05 | Katalog deltasının birimi **aggregate root**'tur: `CampaignProductVariant`, `MenuOrganizationUnit` gibi ilişki tabloları `OwnsMany` ile map'lendiği için audit alanı taşımaz ve kendi başlarına "ne zaman değişti"ye cevap veremez. Kök değişince çocukları bütün olarak gider; karşılığında ilişki değişiminde kökün `LastModificationTime`'ı güncellenmek zorundadır (REST-296) | Kabul |
| 2026-09-06 | Kimlik verisi kutuya **kataloğun kanalından ayrı** iner (`api/sync/identity`): içerik sır taşır (PIN hash'i), gecikmesinin sonucu yanlış fiyat değil iptal edilmiş kullanıcının giriş yapabilmesidir ve bu yüzden aralığı 30 sn'dir (katalog 5 dk). Kapsam, kutunun şubesi **ve ataları**dır — bölge müdürü şubede giriş yapabilmelidir (REST-297) | Kabul |
| 2026-09-06 | Kimlik snapshot'ında **kullanıcılar delta, yetki kümesi tam** gelir. Sebep ABP'nin veri modelidir, tercih değil: `PermissionGrant` hiç denetim alanı taşımaz, `IdentityRole`'da `LastModificationTime` yoktur ve silinmesi fizikseldir. Damgaya dayalı delta bunlarda sessizce yanlış çalışır — geri alınan izin kutuda sonsuza dek yaşardı. Kutu bu kümeyi **aynalar** (listede olmayanı siler); kullanıcıyı ise silmez, pasifleştirir (geçmiş kayıtların denetim izi kırılmasın) (REST-297) | Kabul |
| 2026-09-06 | Kutuda giriş **PIN iledir**, parola ile değil: parola hash'i kutuya replike edilmediği için parola yolu zaten çalışamaz. Kutu kendi çerezini kendi adıyla (`.Restaurant.BranchBox.Identity`) verir ve yetkisiz isteğe 302 değil **401** döner — yönlendirilecek giriş sayfası yok, React istemci kendi ekranını açar. PIN deneme sınırı için ayrı ayar açılmadı, oturum kilidinin `MaxPinUnlockAttempts` ayarı kullanılıyor (REST-297) | Kabul |
| 2026-09-06 | Çevrimdışı oturum ömrü **yapılandırılabilir bir güvenlik/süreklilik dengesidir** (`BranchBox:OfflineSessionLifetime`, varsayılan 7 gün). Kutu bu süreden uzun süre buluta ulaşamazsa yeni giriş kabul edilmez ve açık oturumlar düşer: iptal haberinin gelmemiş olma ihtimali kabul edilemez hâle gelir. Süre kısaltılırsa normal bir kesinti şubeyi durdurur, kaldırılırsa çalınıp ağdan koparılmış kutu süresiz satar. Katalog bayatlığı bundan ayrıdır ve satışı durdurmaz (REST-297) | Kabul |
| 2026-09-06 | İptal edilen kullanıcının **açık oturumu bir sonraki istekte düşer**: kullanıcının aktifliği her istekte kontrol edilir. ASP.NET'in güvenlik damgası doğrulamasına bırakılamazdı — varsayılan 30 dakikada bir çalışır ve pasifleşme damgayı değiştirmediği için onu zaten hiç görmez (REST-297) | Kabul |
| 2026-09-06 | Kutudaki giriş denemeleri **ayrı bir tabloya** (`BranchBoxLoginAuditLogs`) yazılır, oturum kilidi denetim tablosuna değil: giriş denemesi kullanıcı BİLİNMEDEN de kaydedilmelidir ("olmayan kullanıcılarla deneniyor" bir saldırı işaretidir) ve `UserId` zorunlu bir tabloya yazılamaz. PIN hiçbir biçimde saklanmaz. Kayıt kutuda kalır; buluta taşınması komut replay altyapısına bağlıdır (REST-297, REST-298/299) | Kabul |
| 2026-09-06 | Deneme sayacı ve denetim kaydı **kendi iş biriminde** yazılır (`requiresNew: true, isTransactional: false`). Aksi hâlde hemen ardından atılan `BusinessException` isteğin iş birimini geri alır, sayaç artışı ve denetim satırı kaybolur; deneme sınırı üretimde hiç dolmaz. Test host'ları iş birimi işlemlerini kapattığı için bu hata testlerde görünmez (REST-297) | Kabul |
| 2026-09-06 | Yetki kümesi **her sayfada** taşınır, yalnız son sayfada değil. Ara tasarımda son sayfada gönderiliyordu; kullanıcı-rol ve kullanıcı-şube atamaları o satırlara yabancı anahtarla bağlı olduğu için sayfalı ilk senkron FK ihlaliyle düşüyordu. Küme sayfaya değil tüm kapsama göre hesaplandığından her sayfada göndermek aynı doğru sonucu verir ve küçüktür (REST-297) | Kabul |
| 2026-09-06 | BranchBox satış mutasyonları açık metot listeleriyle değil uygulama servisi üzerindeki **`SyncCommand` sözleşmesi** ile outbox'a alınır; domain değişikliği ve komut kaydı aynı ABP Unit of Work/transaction'ındadır. Teslim şube bazında monoton `Seq` ile yapılır, rollback'in bıraktığı sıra boşlukları kabul edilir; en eski kayıt başarıyla tamamlanmadan sonraki gönderilmez. Süresi dolan lease süreç çökmesinden sonra yeniden alınır, kalıcı hata dead-letter olup kuyruğu görünür biçimde durdurur. Bulut replay ucu REST-299 kapsamında olduğundan gönderici varsayılan kapalıdır (REST-298) | Kabul |
| 2026-09-06 | Bulut replay yalnız sunucudaki kapalı `CommandName + PayloadVersion` kayıt listesini çalıştırır; payload'daki CLR servis/metot adı yürütülmez. Kutu kimliği kayıttan çözülür, aktörün şube kapsamı ve komutun açık yetki politikası yeniden doğrulanır. `SyncCommandInbox` sıra ve komut kimliğini kalıcı tekilleştirir; domain değişikliği, stok/muhasebe olayları ve başarılı inbox aynı transaction'da, hata/istisna kaydı rollback sonrasında ayrı transaction'dadır. Fiziksel etkiler replay bağlamında bastırılır, olgusal etkiler korunur; her yerel event handler `ReplayBehavior` ile sınıflandırılmadan host açılamaz. Sipariş satırlarının veritabanı üretimli `int` kimlikleri kutu-bulut eşlemesinde saklanır, GUID aggregate/ödeme/hareket kimlikleri ve `OccurredAt` korunur. Özellik bulutta varsayılan kapalıdır (REST-299/300) | Kabul |
| 2026-09-06 | Kutu satış zamanı, HTTPS heartbeat'ten alınan bulut saati + monoton sayaçla üretilir; OS saatinin geriye sıçraması zamanı geri almaz, health/log alarmı üretir. Terminal sapması istek başlıklarından ölçülür ve satış engellenmeden merkeze taşınır. Offline `BusinessDate` replay'de yeniden hesaplanmaz; inbox kutu zamanı ile bulut varışını ayrı saklar. Saat otoritesi kontrollü dağıtım için varsayılan kapalıdır (REST-301) | Kabul |
| 2026-09-07 | BranchBox normal başlangıçta şemayı ABP worker'ları başlamadan önce kontrol eder. Veritabanı yoksa veya migration geçmişi boşsa ilk kurulumu otomatik tamamlar; veri taşıyan mevcut bir şemada bekleyen migration varsa başlangıcı durdurur. Mevcut şemayı servis içinde sessizce yükseltmek reddedildi: imzalı paket updater'ının açık kasa kontrolü, yedek ve rollback zincirini atlar. Geliştirmede açık `--migrate-database` komutu kullanılabilir. | Kabul |
| 2026-09-09 | Offline kapsamı **satış + salt okunur geçmiş** olarak genişletildi; 2026-09-03'teki "yalnızca satış / son N gün" kararı revize edildi. Şubenin kendi sipariş, kasa, iş günü, stok ve reçete geçmişi kutuda yerelden açılır ve bulut kapalıyken hiçbir istek bulut URL'sine gitmez. Geçmiş kutuda **salt okunur**dur; cross-branch görünüm ve konsolide raporlama bulut portalında kalır (REST-319) | Kabul |
| 2026-09-09 | İlk kurulum aktarımı bulut veritabanının fiziksel backup/restore'u **değildir**: yalnız ilgili kiracı ve şubeye ait, bağımlılık kapanışı alınmış bir **BranchBootstrapPackage** üretilir. Katalog/kimlik delta kanalı (REST-296/297) korunur; bootstrap **ayrı bir sözleşmedir**, delta kanalı tarihsel aktarım için genişletilmedi. Aktarım kimlikleri, audit alanlarını, soft-delete durumunu ve tarihsel ilişkileri korur; yeniden seed veya yeni kimlik üretmez. Tek fiziksel şema ve migration seti kullanılmaya devam eder (REST-319) | Kabul |
| 2026-09-09 | Kapsam **default-deny** bir kayıt defterinden (`BootstrapSectionRegistry`) okunur; sınıflandırılmamış entity pakete giremez ve mimari test kırılır. Kalıp `SyncReplayRegistry`/`ReplayBehavior`'dan (REST-299) alındı — orada da sınıflandırılmamış handler host'u açtırmıyor. Gerekçe kaydı `modules/restaurant.sync/BOOTSTRAP-SCOPE.md`; ayrışırlarsa **kod haklıdır**. Global query filtresi kapsamı vermeyen entity'lerde (`OrderSequence`, `StockTransfer`, `Payment`, `BranchOperationState`) filtre elle yazılır ve negatif izolasyon testi zorunludur (REST-319) | Kabul |
| 2026-09-09 | Enrollment ile aktivasyon **ayrıldı**: `Pending → Enrolled → Syncing → Ready → Active` (+ `Failed`). Yeni durumlar mevcut `BranchBoxStatus`'e eklenir, `Active=2` sayısal değeri korunur (mevcut satırlar bozulmaz, pilot kutular backfill ile Active kalır). Ayrı bir `BootstrapState` alanı **reddedildi** — iki durumu senkron tutma yükü getiriyordu. `EnsureActive()` ikiye ayrılır: `EnsureConnectable()` (Enrolled/Syncing/Ready/Active → heartbeat, katalog, paket indirme) ve `EnsureActive()` (yalnız satış ve komut gönderimi). `Active`'e geçiş tek, atomik ve audit edilen bir bulut operasyonudur; enrollment cevabı tek başına kutuyu Active yapmaz (REST-319/317) | Kabul |
| 2026-09-09 | Paket **materyalize edilir**, canlı sorgudan üretilmez: aynı chunk yeniden istendiğinde aynı byte'lar dönmeli ki SHA-256 doğrulaması anlam taşısın. Chunk'lar ABP `BlobStoring` container'ında (her iki host'ta zaten kayıtlı), manifest `Restaurant.Sync.Domain`'de `BranchBootstrapPackage` entity'sinde durur; ek altyapı kurulmadı. Katalog delta'sının `HasMore` + sayfa modeli bootstrap için yetersizdir çünkü içerik turlar arasında değişir (REST-319) | Kabul |
| 2026-09-09 | Sipariş satırlarının veritabanı üretimli `int` kimlikleri bootstrap'ta **korunur**: `OrderLines`/`OrderLineModifierSelections` identity kolonu import sırasında `IDENTITY_INSERT` ile yazılır, bölüm sonunda `DBCC CHECKIDENT` ile reseed edilir ve reseed doğrulama adımına dâhildir. Korumamak REST-299'un kutu↔bulut satır eşlemesiyle çelişirdi; reseed etmemek kutuda açılan ilk siparişte PK çakışması üretir (REST-319) | Kabul |
| 2026-09-09 | Cutover kilidi `BranchOperationState` üzerinden verilir — entity bilinçli olarak `IMultiOrganizationUnit` taşımadığı için guard fail-open olmaz. `IsStockFrozen`'dan **ayrı** bir bayraktır: stok dondurma yalnız stok etkili işlemleri kapatır, cutover **tüm** şube yazmalarını kapatmalıdır. Order ve CashSession bu guard'ı bugün çağırmıyor; çağrılar eklenmeden kilit tutmaz. Kilit API seviyesinde açık iş hatası döndürür, sessiz veya kısmi yazma yapılmaz (REST-319) | Kabul |
| 2026-09-09 | Geçmiş penceresi bölüm bazında yapılandırılır ve manifestte açıkça taşınır: katalog, reçete, tanım ve `RecipeVersion` aileleri **tam** (pencerelenirse eski sipariş çözülemez), operasyonel geçmiş varsayılan **12 ay**. Kabul kriteri "en az bir yıl" ile ADR'nin "son N gün" ifadesi arasındaki çelişki bu şekilde kapatıldı (REST-319) | Kabul |
| 2026-09-11 | Bootstrap satırları **EF model metadata'sı üzerinden** taşınır (`BootstrapRowSerializer`: sütun adı → değer, owned çocuklar iç içe, shadow sahiplik FK'ları atlanır); entity'lerin CLR property'leriyle System.Text.Json serileştirmesi **reddedildi** — `private set` alanları sessizce varsayılana döndürüyordu (`OrderSequence.LastNumber` 3 → 0, kutu numarayı sıfırdan üretip çakışacaktı). Mevcut satır güncellenirken eşzamanlılık belirteçleri yazılmaz (ABP güncel damgayı beklenen orijinal sayar). Bölümler tip başına açık `where` taşıyan kümelerden genel bir exporter ile üretilir; üretim sırasında soft-delete ve şube global filtreleri kapalıdır. Kutuda tek bir genel importer vardır ve kapsam kayıt defteri (`Sync.Domain`'e taşındı) orada **izin listesidir**: sınıflandırılmamış, `Excluded` ya da başka bölüme ait tip yazılmaz; satırda `TenantId`/`OrganizationUnitId` sütunu varsa kutunun kapsamıyla eşleşmek zorundadır (REST-319) | Kabul |
| 2026-09-11 | Kullanıcı, rol, izin, şube ağacı ve PIN başlangıç paketine **girmez**; mevcut kimlik kanalı (REST-297) tam snapshot olarak taşır. Registry'de bu tipler yeni `ExternalChannel` sınıfındadır: pakette görülürlerse kutu reddeder. Genel satır importer'ıyla taşımak **reddedildi** — kimlik kanalı `IdentityUser`'ın korumalı ctor'u ve yetki verisinde damga olmaması tuzaklarını zaten çözmüş ve test edilmişti. Kanalın sayfa sınırına takılıp takılmadığı sonuca eklendi (`IdentitySyncResult.HasMore`): başarılı bir tur bitmiş bir snapshot değildir. `Tenant`, `Settings`, `Features` paket bölümü olarak kalır; `Settings` yalnız bu kiracının (`T`) ve bizim modüllerin (`Devices.`, `Inventory.`, `Order.`, `Product.`, `Recipe.`, `Shared.`) anahtarlarını taşır — kiracı ayarlarında sır olabilir, global (`G`) ayarlar host verisidir (REST-319) | Kabul |
| 2026-09-11 | **Ready kapısı** bulutta, kutunun raporuyla çalışır; kutunun "hazırım" demesi tek başına bir şey ifade etmez. Kurallar sırayla: kimlik kanalı tamam → her zorunlu bölümün uygulanan sayısı manifestle aynı → registry'nin zorunlu saydığı her bölüm pakette. Tanımı henüz yazılmamış zorunlu bölüm de kapıyı geçemez; yarım tanımlı bölüm ise mimari testle imkânsızdır (tanım, registry'deki bütün kök tipleri kapsamak zorunda). Red istisna değil karar olarak döner ve kutuyu `Failed`'a düşürür. Kutu manifesti ilk istediğinde durum `Enrolled/Failed → Syncing` olur (REST-319) | Kabul |
| 2026-09-11 | Aktivasyon cutover kilidini **aynı iş biriminde** kaldırır. Ayrı yapılsaydı ya kutu `Active` iken şube kilitli kalır (bulut replay'i dâhil hiçbir yazım geçmez) ya da kilit kalkar ama aktivasyon geri alınır. Kilit başka bir kutuya aitse aktivasyon reddedilir. Bilinen boşluk: kilit kalktıktan sonra bulut portalı şubeye yeniden yazabilir; aktif kutuya yönelik bulut mutasyonlarının yönlendirilmesi story'de açıkça kapsam dışı (REST-319) | Kabul |
| 2026-09-11 | `OrderLineModifierSelection` **value object** oldu (ABP `ValueObject`): kimliği ve yaşam döngüsü yoktu, satır oluşturulurken bir kez yaratılıp hiç değişmiyordu, kimliğine hiçbir yer başvurmuyordu. Veritabanının ürettiği `int Id` kaldırıldı; anahtar `(OrderLineId, Position)`, sırayı `OrderLine` ctor'u atar. Sebep K2: sipariş satırı kimliklerini korumak `IDENTITY_INSERT` gerektiriyor ve SQL Server bir oturumda yalnız **bir** tabloda açık tutabiliyor; ikinci identity tablosu bunu imkânsız kılıyordu. `OrderLine` value object **yapılmadı** — durum geçişleri (`MarkFired`→`MarkDelivered`, `Void`, `Comp`, `MarkWaste`) ve kimlikle çağrılan komutları (`VoidLineAsync(lineId)` vb., REST-299 `lineMap`) var. Doğal anahtar `(OrderLineId, ModifierOptionId)` **reddedildi**: aynı seçenek bir satırda iki kez seçilebiliyor, geçmiş veride kopya varsa birincil anahtar kurulamazdı. `Position` eşitliğe dâhil (kopyalar değer olarak birleşmesin). Ayrı tablo korundu (JSON sütunu reddedildi: SQL'den sorgulanabilirlik ve FK bütünlüğü kalsın). Migration elle yazıldı — EF'in ürettiği identity kaldırma SQL Server'da çalışmıyor (REST-319) | Kabul |
| 2026-09-11 | Bootstrap katalog ve reçete bölümleri **katalog kanalıyla aynı uygulanabilirlik kuralını** izler: şube listesi boşsa tüm şubeler, doluysa bu şube listede olmalı. Owned şube listesi pakete **yalnız bu şubeyle** girer (komşu şubelerin kimlikleri sızmasın); kutu aynı kontrolü owned çocuklara inerek tekrarlar. Bölüm sırası ve `DependencyOnly` kapanışı entity alanlarından değil **EF FK kısıtlarından** çıkarılır: `GoodsReceipt → PurchaseOrder` yüzünden satın alma siparişi `Required`/445'e alındı (pencere içi mal kabulün gösterdiği eski sipariş de girer), `Ingredient.PreferredSupplierId` tedarikçi kapanışına eklendi. Bilinen risk: `ProductVariant.DepartmentId` başka şubenin departmanını gösterirse iki kanalda da FK ihlaliyle yüksek sesle düşer — sessizce null'a çevrilmez (REST-319) | Kabul |
| 2026-09-12 | **Kutu tarafı aktarım akışı (Faz 6).** Sıra zorunlu: önce kimlik kanalı snapshot'ın SONUNA kadar koşar (`HasMore` bitene dek), sonra paket uygulanır, en sonunda rapor verilir. Ters sırada kutu "veri tamam" görünürken kimse giriş yapamazdı. Kutu kendini hazır ilan ETMEZ; ne uyguladığını bildirir, `Ready` kararını bulut verir. **Aktivasyon kutuya heartbeat ile döner:** yanıt kutunun buluttaki durumunu taşır ve kutu bunu kalıcı kimlik dosyasına yazar — yalnız bellekte tutulsaydı her yeniden başlatma kutuyu bir sonraki heartbeat'e kadar satışa kapatırdı; alan boş gelirse (eski bulut sürümü) kutunun elindeki bayrağa DOKUNULMAZ. **Aktarılan geçmiş salt okunur:** ilgili controller'lar okuma ve yazmayı aynı yol önekinde topladığı için beyaz liste fiil ayrımı yapar (`GET`/`HEAD` geçer, yazma 404). Aksi hâlde şube kutuda yeni belge üretir ve bulut onu hiç görmezdi (REST-319) | Kabul |
| 2026-09-12 | **Siparişler (K2).** Sipariş + owned satırlar/seçili modifiyeler kökle, ödeme ve sahiplik geçmişi ayrı kümelerle ama **aynı pencerenin siparişlerine bağlı** taşınır (ikisi de Order'a gerçek FK). Satırın int identity kimliği korunur; bunun için özel bir Orders importer'ı YAZILMADI — kural genel yazım yolunda, identity tablosu EF metadata'sından bulunuyor (`BootstrapIdentityInsert`): `SET IDENTITY_INSERT` + `DBCC CHECKIDENT … RESEED`, SQL Server dışında devre dışı. Sebep: kutuya giden yedi owned tablo daha int identity taşıyor (PurchaseOrderLines, GoodsReceiptLines, SupplierReturnLines, StockCountLines, StockTransferLines, ProductionOrderLines, IngredientUnitConversions) — özel importer yalnız siparişi kurtarır, diğerleri SQL Server'da sessizce patlardı. Kök başına birden fazla identity tablosu mimari testle yasak (SQL Server oturumda tek tabloya izin veriyor). Owned koleksiyonlar artık **anahtarla eşleştirilerek** yenileniyor (sonuç aynı, ama aynı anahtarlı çocuğu yeni örnekle değiştirmek EF'te kimlik çakışması veriyor). `Payment`'ın yazılabilir repository'si bilerek kayıtlı olmadığı için DbContext salt-okunur repository üzerinden çözülüyor; domain'e yazma yolu açılmıyor (REST-319) | Kabul |
| 2026-09-12 | **Kutu geçişinin yönetimi: host yürütür, kiracı izin verir.** Cihaz envanteri, enrollment, kimlik sırrı, telemetri, teşhis, paket üretimi ve aktivasyonun yürütülmesi **host** işidir — kutuyu dükkâna kuran, geceyi orada geçiren ve arızayı çözen taraf odur. Şubenin yazmaya kapanması ve yazma otoritesinin devri ise kiracının **ticari** kararıdır; zararı o öder. Bu yüzden kiracı bir **cutover onayı** verir (hangi şube, hangi kutu, hangi süre) ve host `prepare`/`activate`'i ancak geçerli onayla çalıştırır. Onay yetkisi **şube kapsamındadır**: onayı veren, günü kapatan şube müdürüdür — bugünkü kiracı-geneli kutu izinleri bu modelde yetersiz, izinler şubeye daraltılmalı. Aktivasyon düğmesini kiracıya vermek REDDEDİLDİ (kurulumu yapan ve teşhis edebilen taraf host); onaysız host aktivasyonu da reddedildi (kiracının dükkânı habersiz kapanırdı). Acil host müdahalesi normal yoldan AYRI, gerekçeli ve denetlenen bir izindir (REST-321, REST-322) | Kabul |
| 2026-09-12 | **Tek yazar garantisi ve geçişten çıkış yolları.** Şube durumu aktif kutuyu taşır; aktif kutusu olan şubeye **bulut portalından yazılamaz**. Kural "bulut kaynaklı yazmayı reddet" diye kurulamaz — replay bulutta koşar, yani kutunun kendi satışları da reddedilirdi; reddedilen, **replay kapsamı dışındaki** yazmalardır. Yarıda kalan geçiş için **iptal** yolu eklenir: kilidi açar, onayı serbest bırakır, gerekçe ister ve host ile kiracının İKİSİNE de açıktır. Bugün kilidi yalnız aktivasyon kaldırıyor (`ReleaseCutoverLockAsync` tek çağrı yeri), yani kalıcı olarak başarısız bir aktarım şubeyi satışa kapalı bırakıyor ve tek çıkış veritabanına elle müdahale. Aktif kutunun iptali otoriteyi buluta OTOMATİK geri vermez: şube `RecoveryRequired` olur ve kurtarma tamamlanmadan başka kutu aktive edilemez. Kutunun askıdaki satışları iptalden sonra da kabul edilir (satış fiilen yapıldı; reddetmek kasayı ve stoku tutarsız bırakırdı) — dolayısıyla acil iptal "şube durdu" demek DEĞİLDİR: kutu açık günü kapanana kadar satmaya devam eder ve oturumlar `OfflineSessionLifetime` kadar yaşar, kurtarma prosedürü bunu varsayar. Sahada aktive edilmiş kutu bulunmadığı için kural geriye doldurma ve ikinci bir rollout bayrağı olmadan istisnasız uygulanır (REST-321) | Kabul |
| 2026-09-12 | **Tek yazar kuralı YAZMA OTORİTESİNE bağlanır, host'a değil (uygulama kararı).** `EnsureBranchWritesAllowedAsync` cutover kilidini, kutu sahipliğini ve kurtarma durumunu yalnız `WriteAuthorityKind.Cloud` bağlamında uygular; şube adına yürüyen her yazma (kutunun kendi yazımı **ve** bulutta koşan replay) geçer. Bu, kabul kriteri 4'ü doğal olarak sağlamanın yanında bir arızayı da kapatıyor: `BranchOperationState` başlangıç paketine kilit KONDUKTAN sonra girdiği için kutuya giden kopyada `CutoverLockedAt` doludur ve kutu tarafında kilidi kaldıran hiçbir akış yoktur — kural her otoriteye uygulansaydı aktive edilen kutu kendi veritabanında satış yapamazdı. Karşılığında cutover kilidi artık replay'i engellemiyor; kabul edilebilir, çünkü geçiş kapalı dönemde yapılır ve reddedilen geç satış (REST-321 kararı gereği) zaten istenmeyen sonuçtur (REST-321) | Kabul |
| 2026-09-12 | **Cutover onayının yaşam döngüsü.** Bir kutu için tek açık onay bulunur; onay yalnız erişilebilen şube için verilebilir (`IOrganizationUnitScopeProvider`). Önkoşul (açık sipariş/kasa/gün) onay anında DEĞİL `prepare` anında kontrol edilir: gerçek akış "müdür öğleden sonra onaylar, gece geçiş yapılır" ve önkoşulu onaya bağlamak pencereyi gereksiz daraltırdı. `prepare` onayı ürettiği pakete bağlar; teknik nedenle üretilen yeni paket aynı onayı yeniden bağlar (kiracıyı her denemede yeniden onaya çağırmak geçişi imkânsız kılardı); aktivasyon onayı **tüketir** ve onay bir daha kullanılamaz. Pakete bağlanmış onay, tüketilene veya açıkça geri alınana kadar YAŞAR — süre yalnız yeni bir geçiş BAŞLATMAYI engeller; aksi hâlde kilitli şube + süresi dolmuş onay, yalnız acil müdahaleyle çıkılan bir kilitlenme olurdu. Süre koda gömülmez, ayardır (REST-322) | Kabul |
| 2026-09-13 | **Katalog başlangıç paketinden çıkarıldı; mevcut katalog snapshot kanalı ilk kurulum kanalı oldu.** `ProductComponent`, `ModifierIngredientDelta` ve ürün-modifiye bağları snapshot sözleşmesine ve kutu uygulayıcısına eklendi; katalog kanalı son sayfaya ulaşmadan Ready verilmez. Aynı veriyi hem materyalize paketten hem canlı snapshot'tan taşımak reddedildi: iki yazma yolu kapsam ve sıra açısından ayrışıyor, kutudaki mevcut katalogla bootstrap satır importu çakışabiliyordu. `ProductCostSnapshot` katalog tanımı değildir; salt okunur maliyet geçmişi için başlangıç paketindeki ayrı, opsiyonel ve 12 aylık `CostSnapshots` bölümü olarak kalır. | Kabul |
| 2026-09-12 | **Host/kiracı yüzeyleri AYRI uygulama servisleri ve AYRI rota önekleri olur (uygulama kararı).** Host uçları `api/host/...` altında toplandı: kutunun LAN'a açtığı beyaz liste ÖNEK eşlemesiyle çalıştığı için (`ApiAllowListMiddleware`), host yürütmesinin kutuda açılması böylece önek düzeyinde imkânsız olur — aynı controller'ı kiracı önekine koymak, beyaz listeye bir gün eklenen tek bir satırın host yönetimini şube LAN'ına açması demekti. Host uçları kutu kaydını `IMultiTenant` filtresi kapalıyken bulur, sonra işi `CurrentTenant.Change(box.TenantId)` bloğunda yapar; filtreyi kapalı bırakmak ikincil okumaların (şube adı, `BranchOperationState`) yanlış kiracıdan gelmesi olurdu. Denetim izindeki **actor tarafı** `ICurrentUser`'ın kendi kiracı talebinden okunur, `ICurrentTenant`'tan DEĞİL: host uçları işi kiracı bağlamında yaptığı için ambient kiracıya bakan bir kural host eylemlerini "kiracı" diye kaydederdi (REST-322) | Kabul |
| 2026-09-13 | **Reçete/hammadde tanımları ayrı, parçalı bir tam ayna kanalından iner.** IngredientDefinition ve uygulanabilir Recipe/RecipeVersion ailesi bootstrap'ın EF satır biçimiyle taşınır; snapshot hash'i ile 512 KiB parçalar tamamen doğrulanmadan uygulanmaz, watermark aynı transaction'da ilerler. Stok/lot/hareket şubenin, product modifier/bileşen ilişkileri katalog kanalının yazarlığında kalır. Açık satırın stok sonucu `OrderLineConsumptionPlan` ile satır ekleme anında dondurulur; kullanım bayrağı eski açık satırlar boşaldıktan sonra açılır (REST-327; ayrıntı `modules/restaurant.sync/DEFINITION-SYNC.md`) | Kabul |
| 2026-09-18 | **Aktif kutulu şubenin operasyonel stok yazarı BranchBox'tır.** Bulut portalı yazmayı doğrudan yapmaz; tenant bazlı varsayılan kapalı kanalda kalıcı `BranchCommand` kuyruğuna bırakır. Kutu açık kayıt listesinden çalıştırır, yerel inbox + domain değişikliği + normal sync outbox aynı transaction'dadır; bulut komutu causation kimlikli replay kabul edilince tamamlar. Mal kabul, sayım, üretim, manuel hareket, tedarikçi iadesi ve transfer kapsam içindedir; katalog/reçete/satınalma tanımları bulut otoritesinde kalır (REST-329). | Kabul |
| 2026-09-18 | **Filo rollout'u: çekilen hedef durum + halkalar + otomatik durdurma.** Kutu kendi güncellemesini uygulamaz; ayrı yetkili `UpdateAgent` uygular ve imzayı kendisi doğrular. Sertifika anahtarı kutuda üretilir (CSR), kutu başına ad, ayrı alt bölge; ortak wildcard ve buluttan anahtar indirme reddedildi. Paket doğrulaması bulut ve updater arasında tek kütüphanede (REST-331) | Kabul |
| 2026-09-18 | **Kanal sağlığı ayrı projeksiyon; durum saklanmaz, okuma anında hesaplanır.** Hedef bulutun kendi kaynağından gelir (feed akışı / sunulan ayna özeti), kutunun bildirdiği hedefe güvenilmez. `BranchBox`'a kanal kolonu eklemek reddedildi (sekiz kanal × ~on alan, sorgulanamaz). Rollout/sertifika hedefleri REST-331'e bağlı (REST-330) | Kabul |
| 2026-09-26 | **Kalıcı replay reddi kuyruğu kalıcı olarak DONDURMAZ; dead-letter kendiliğinden yeniden denenir.** Sıra garantisi korunur (başarısız komut geçilmez), ama kuyruğun başındaki dead-letter komutu `DeadLetterRetryInterval` (varsayılan 15 dk) sonra kutu worker'ınca yeniden gönderilir. Bulut başarısız inbox satırını silmez; aynı satır üzerinde yeniden yürütür (ret rollback olduğu için yan etkisizdir), başarıda `SyncException.Resolved`, yeniden retde `AttemptCount` artar. Gerekçe: sahada rastlanan retlerin çoğu sonradan giderilen bir durumdan gelir (bulutta kapanmamış önceki gün); eski davranışta tek ret şubenin bütün satışlarını buluttan koparıyor ve kurtarma ancak iki veritabanında elle SQL ile mümkündü. Elle tetiklenen uç nokta/ekran reddedildi (izin tanımı + FED işi, operatör gecikmesi). Görünürlük heartbeat'teki dead-letter sayısıyla sürer | Kabul |
| 2026-10-28 | **Kutu sürüm imzası iki katmanlı güvene dayanır; sürüm paketi yalnız CI'da üretilir.** Kutular yalnız offline kök anahtara (iki YubiKey) güvenir; kök, güvenilen sürüm imza anahtarları listesini (sürüm no, geçerlilik, iptal) imzalar ve liste her güncellemeyle kutuya gider. Paket yalnız elle tetiklenen GitHub Actions iş akışında, korumalı `v*` etiketinden üretilir. Aşama 1: imza anahtarı GitHub Environment secret'ında; Aşama 2 (10+ kutu, ikinci yazar, sözleşme ya da sızıntı şüphesi): HSM. Geliştirici makinesinde düz dosya, deploy keys, tam TUF, Sigstore ve yalnız Authenticode reddedildi (`docs/decisions/0019`) | Yerini 0020 aldı |
| 2026-10-28 | **Sürüm paketi CI'da tek imza anahtarıyla üretilir; yeni anahtar kutuya imzalı güncellemeyle gider.** Paket yalnız elle tetiklenen GitHub Actions iş akışında, korumalı `v*` etiketinden üretilir; özel anahtar GitHub Environment secret'ında, şifreli yedeği parola yöneticisinde; açık anahtar depoda. Kutu, imzalı güncellemenin taşıdığı açık anahtarları güvendiği klasöre ekler; anahtar değişimi iki sürümde yapılır. Kök anahtar ve imzalı liste (ADR 0019) işin büyüklüğüne göre fazla bulundu; sızan anahtar iptal edilemez (`docs/decisions/0020`) | Kabul |
| 2026-09-14 | **Katalog ve kimlik deltaları payload'sız transactional change-feed kullanır.** İş yazımı ve outbox aynı transaction'dadır; tenant + OU + kanal sequence'i bulutta kalıcıdır. Kutu projection + inbox + cursor'ı atomik uygular; tekrar no-op, boşluk/retention aşımı tam snapshot'tır. PIN materyali outbox/feed/audit'e girmez. İki kanal ayrı, varsayılan kapalı tenant bayraklarıyla açılır; timestamp yolu rollback için korunur. Yapılandırma ve tanım/reçete tam ayna kalır (REST-328; ayrıntı `modules/restaurant.sync/CHANGE-FEED.md`) | Kabul |

## Bilinen tutarsızlıklar

- `README.md` ve `apps/Restaurant.Web/Data/WebDbSchemaMigrator.cs` içindeki yorum
  `WebMigrationsDbContext`'ten "migration'ların tek kaynağı" diye söz ediyor; böyle
  bir sınıf artık kodda yok, migrator doğrudan `WebDbContext` çözüyor. Doküman ya da
  kod birinden biri düzeltilmeli.
- Depoda **16 test temiz HEAD'de başarısız** (2026-09-03'te ayrı worktree ile doğrulandı):
  shared 7, recipe 6, inventory 2, product 1; order temiz. Aralarında saf string eşleşmesi
  yapan `OnboardingEnforcementPolicy_Tests` gibi altyapıdan bağımsız testler de var.
  Sahibi belirlenmemiş; yeşil bir taban olmadan regresyon tespiti zorlaşıyor.
  2026-09-04'teki yeniden yapılandırmadan sonra da AYNI 16 test başarısız — sayı ve dağılım
  değişmedi, yani yapı değişikliği regresyon üretmedi.
- ~~`OrderSequence` entity'si ve tablosu var ama hiçbir yerden çağrılmıyor~~ —
  **kapandı.** REST-308 ile `OrderManager.GenerateOrderNumberAsync` sayacı fiilen
  kullanıyor (`IOrderSequenceRepository.GetOrCreateAsync`); rastgele son ek kaldırıldı.
  Not: entity `IMultiTenant`/`IMultiOrganizationUnit` taşımaz, `OrganizationUnitId` düz
  alandır — global query filtresi yoktur ve kapsam daraltan her sorgu filtreyi elle
  yazmak zorundadır (REST-319 kapsam matrisinde `Manual`).
