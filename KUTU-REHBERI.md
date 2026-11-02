# Şube Kutusu (BranchBox) Rehberi

Bu rehber, şube kutusunu ve kutunun bulut uygulamasıyla (Restaurant.Web) ilişkisini anlatır.
Projeyi hiç bilmeyen biri için yazıldı. Önce büyük resmi verir, sonra parçalara iner.
Her bölümde ilgili sınıf ve metotlara bağlantı vardır; tıklayıp koda gidebilirsin.

> **Kaynaklar arası ilişki.** Mimari kararların gerekçesi [ADR.md](ADR.md)'dedir. Çalıştırma
> komutları [README.md](README.md)'dedir. Operasyon adımları
> [REST-331 runbook](etc/branchbox/REST-331-fleet-rollout-runbook.md)'undadır. Bu rehber
> hepsini tek bir hikâyede birleştirir. İkisi çelişirse **kod haklıdır**.

## İçindekiler

1. [Önce sözlük](#1-önce-sözlük)
2. [Büyük resim: bulut ve kutu](#2-büyük-resim-bulut-ve-kutu)
3. [Kod tabanının haritası](#3-kod-tabanının-haritası)
4. [Kutunun içinde neler çalışır?](#4-kutunun-içinde-neler-çalışır)
5. [Kontrol mekanizması: bir isteğin yolculuğu](#5-kontrol-mekanizması-bir-isteğin-yolculuğu)
6. [Kutunun kimliği ve yaşam döngüsü](#6-kutunun-kimliği-ve-yaşam-döngüsü)
7. [Kurulum](#7-kurulum)
8. [Senkronizasyon](#8-senkronizasyon)
9. [Güncelleme, filo dağıtımı ve sertifika](#9-güncelleme-filo-dağıtımı-ve-sertifika)
10. [Saat, cihazlar ve sağlık kontrolleri](#10-saat-cihazlar-ve-sağlık-kontrolleri)
11. [Kim ne yapar?](#11-kim-ne-yapar)
12. [Web projesiyle ilişki](#12-web-projesiyle-ilişki)
13. [Açma/kapama anahtarları](#13-açmakapama-anahtarları)
14. [Sorun giderme](#14-sorun-giderme)
15. [Buradan sonra nereye bakmalı?](#15-buradan-sonra-nereye-bakmalı)

---

## 1. Önce sözlük

Rehberde sık geçen kelimeler:

| Terim | Anlamı |
| --- | --- |
| **Bulut** | Merkezdeki `Restaurant.Web` uygulaması. Bütün kiracıların verisi burada durur. |
| **Kutu (BranchBox)** | Şubede duran küçük bir bilgisayar (mini PC) ve üzerinde çalışan `Restaurant.BranchBox` uygulaması. |
| **Kiracı (tenant)** | Sistemi kullanan işletme. Örneğin "Yıldız Restoran". |
| **Şube (OU)** | Kiracının bir şubesi. Kodda `OrganizationUnit` (kısaca OU) olarak geçer. |
| **Terminal** | Şubedeki kasa veya garson cihazı. Tarayıcıdan kutuya bağlanır. |
| **Host** | Platformu işleten taraf, yani biz. Kiracıların üstündeki yönetim seviyesi. |
| **Senkron** | Kutu ile bulut arasında veri alışverişi. |
| **Outbox** | "Gönderilecekler kutusu". Kutuda yapılan işlem önce yerel bir tabloya yazılır, sonra buluta gönderilir. |
| **Olay** | Kutuda değişen bir kaydın (sipariş, ödeme, kasa, iş günü, stok belgesi) kayıttan sonraki hâli. Kutu olayı buluta gönderir, bulut kaydı aynen yazar (yansıtma). |
| **Snapshot / ayna** | Bir veri kümesinin tam kopyası. Kutu kendi kopyasını buna eşitler. |
| **Delta** | Yalnız değişen kayıtlar. |
| **Heartbeat** | Kutunun buluta düzenli "yaşıyorum" mesajı. İçinde sağlık bilgisi de taşır. |
| **Enrollment** | Kutunun buluta ilk kez kendini tanıtıp kalıcı kimlik almasıdır. |
| **Cutover (geçiş)** | Şubenin yazma yetkisinin buluttan kutuya devredilmesidir. |
| **Worker** | Arka planda sürekli dönen bir döngü. Örneğin "her 5 dakikada kataloğu çek". |
| **Middleware (ara katman)** | Her HTTP isteğinin sırayla geçtiği kontrol noktası. |

---

## 2. Büyük resim: bulut ve kutu

### Kutu neden var?

Restoranda internet kesilebilir. Kesinti olunca satış durmamalıdır. Bu yüzden her şubeye bir
kutu konur. Terminaller internete değil, şubenin yerel ağındaki (LAN) kutuya bağlanır. Kutu
kendi veritabanıyla çalışır. İnternet geri gelince biriken işlemleri buluta gönderir.

```text
                        İNTERNET
   ┌──────────────────────────────────────────────┐
   │              BULUT (Restaurant.Web)          │
   │  Yönetim paneli, raporlar, tüm kiracıların   │
   │  verisi, kutu yönetimi, sürüm dağıtımı       │
   └───────────────▲──────────────────────────────┘
                   │  HTTPS (kutu başlatır, bulut hiçbir zaman kutuya bağlanmaz)
                   │  - satışları gönder          - kataloğu / kullanıcıları çek
                   │  - heartbeat                  - ayarları / reçeteleri çek
   ┌───────────────┴──────────────────────────────┐
   │          ŞUBE KUTUSU (Restaurant.BranchBox)   │
   │  React arayüz (/app) + API + yerel SQL Server │
   │  + yazıcı/kasa/ödeme cihazı sürücüleri        │
   └───────────────▲──────────────────────────────┘
                   │  Şube LAN'ı, HTTPS :8443
        ┌──────────┼──────────┐
   [Kasa terminali]  [Garson tableti]  [Mutfak ekranı]
```

İki kesinti türü vardır ve birbirinden farklıdır:

| Durum | Ne olur? |
| --- | --- |
| **İnternet yok** | Kutu çalışır. Satış devam eder. İşlemler kutuda birikir, internet gelince gider. Kasiyer bir şey yapmaz. |
| **Kutuya ulaşılamıyor** | Şube durur. Yedek prosedür devreye girer (yedek kutu, kâğıt adisyon, nakit). |

### Kutu ayrı bir uygulama değildir

Bu en önemli fikirdir. Kutu, bulutla **aynı iş modüllerini** kullanır. Sipariş, KDV, kampanya
ve stok kuralları tek bir kod tabanında yazılıdır. Kutu bu modülleri başka bir "host"
(çalıştırıcı) ile ayağa kaldırır. Böylece bulut ve şube aynı kuralla hesap yapar ve para farkı
oluşmaz.

```text
                ┌────────── modules/ (ortak iş kodu) ──────────┐
                │ order · product · inventory · recipe · shared │
                │ device · sync                                 │
                └───────────────┬───────────────┬───────────────┘
                                │               │
                 apps/Restaurant.Web     apps/Restaurant.BranchBox
                 (bulut host'u)          (kutu host'u)
                                │               │
                 persistence/Restaurant.Persistence  ← ikisi de AYNI şemayı
                 (WebDbContext + migration'lar)        ve AYNI migration'ları kullanır
```

### Kutunun kapsamı

Kutuda yapılabilenler:

- Satış (sipariş, ödeme), kasa oturumu, iş günü açma/kapama.
- Şubedeki fiziksel stok işlemleri: mal kabul, sayım, üretim, transfer, manuel hareket,
  tedarikçi iadesi.
- Şubenin kendi geçmişini okumak (siparişler, kasa, stok, reçete). Varsayılan pencere 12 aydır.

Kutuda **yapılamayanlar**:

- Katalog, fiyat, reçete ve kullanıcı yönetimi. Bunlar bulutta yapılır ve kutuya iner.
- Başka şubenin verisini görmek. Kutuda yalnız kendi şubesinin verisi vardır.
- Konsolide raporlama. Bu bulutun işidir.

Kutu **tek kiracı ve tek şube** için çalışır. Hangi kiracı ve şube olduğu, kurulumda ayar
dosyasına yazılır ve değişmez.

---

## 3. Kod tabanının haritası

### Üst klasörler

| Klasör | İçerik |
| --- | --- |
| [`apps/`](apps) | Çalıştırılabilir programlar ve testleri. |
| [`modules/`](modules) | İş modülleri. Hem bulut hem kutu bunları kullanır. |
| [`persistence/`](persistence) | Ortak veritabanı bağlamı (`WebDbContext`) ve migration'lar. |
| [`etc/branchbox/`](etc/branchbox) | Kutu paketleme, kurulum, kaldırma betikleri ve runbook'lar. |

### `apps/` altındaki programlar

| Proje | Nedir? | Nerede çalışır? |
| --- | --- | --- |
| [`Restaurant.Web`](apps/Restaurant.Web) | Bulut uygulaması. Yönetim paneli, API, React arayüzü. | Bulut sunucusu |
| [`Restaurant.BranchBox`](apps/Restaurant.BranchBox) | Kutu uygulaması. Satış API'si, React arayüzü, senkron worker'ları. | Kutu |
| [`Restaurant.BranchBox.Bootstrapper`](apps/Restaurant.BranchBox.Bootstrapper) | Windows servisi olarak çalışan küçük başlatıcı. Aktif sürümü bulup kutu uygulamasını başlatır. | Kutu |
| [`Restaurant.BranchBox.Updater`](apps/Restaurant.BranchBox.Updater) | Güncelleme aracı. Yedek alır, migration çalıştırır, sürümü değiştirir, gerekirse geri alır. | Kutu (komut satırı) |
| [`Restaurant.BranchBox.UpdateAgent`](apps/Restaurant.BranchBox.UpdateAgent) | Yetkili güncelleme servisi. Kutunun indirdiği paketi doğrular ve Updater'ı çalıştırır. | Kutu |

Her projenin yanında bir `*.Tests` projesi vardır.

### `modules/` altındaki modüller

Her modül ABP'nin klasik katmanlarına ayrılır:

| Katman | Görevi |
| --- | --- |
| `Domain.Shared` | Sabitler, enum'lar, hata kodları. |
| `Domain` | Entity'ler ve iş kuralları (`*Manager` sınıfları). |
| `Application.Contracts` | Uygulama servisi arayüzleri ve DTO'lar. |
| `Application` | Uygulama servisleri (`*AppService`). İnce kalır, işi Manager'a bırakır. |
| `EntityFrameworkCore` | Veritabanı eşlemeleri. |
| `HttpApi` | Elle yazılmış controller'lar (bulut yüzeyi). |
| `BranchBox.HttpApi` | Kutuda da yayınlanan controller'lar (kutu yüzeyi). |
| `BranchBox` | Yalnız kutuda çalışan kod (worker'lar, istemciler). |

Modüllerin görevleri:

| Modül | Görevi | Kutuyla ilgisi |
| --- | --- | --- |
| [`restaurant.shared`](modules/restaurant.shared) | Çekirdek: kiracı, şube, iş günü, kasa oturumu, PIN, oturum kilidi, ayarlar. | Kutuda vardiya/kasa/PIN buradan gelir. |
| [`restaurant.order`](modules/restaurant.order) | Sipariş, satır, ödeme, masa. | Satışın kalbi. |
| [`restaurant.product`](modules/restaurant.product) | Ürün, varyant, fiyat, menü, kampanya, modifiye. | Kutuda yalnız okunur. |
| [`restaurant.inventory`](modules/restaurant.inventory) | Stok, mal kabul, sayım, transfer, üretim. | Şube operasyonları kutuda yazılır. |
| [`restaurant.recipe`](modules/restaurant.recipe) | Reçete ve sürümleri. | Kutuda yalnız okunur. |
| [`restaurant.device`](modules/restaurant.device) | Kutu kaydı (`BranchBox` entity'si), terminal, cihaz, cihaz komut kuyruğu, sürüm dağıtımı, sertifika. | Kutunun kimliği ve yönetimi burada. |
| [`restaurant.sync`](modules/restaurant.sync) | Kutu ile bulut arasındaki bütün senkron kanalları. | Veri akışının tamamı burada. |

Bağımlılık tek yönlüdür: `apps → modules → shared`. `sync` modülü tek istisnadır. Diğer
modüllerin hepsine bağımlıdır ama hiçbir modül `sync`'i tanımaz.

### `restaurant.device` içindeki özel projeler

| Proje | Görevi |
| --- | --- |
| [`Restaurant.Device.BranchBox`](modules/restaurant.device/Restaurant.Device.BranchBox) | Yazıcı, kasa çekmecesi ve ödeme cihazı sürücüleri (adapter). Simülatörler. Cihaz komut worker'ı. Yalnız kutuda yüklenir. |
| [`Restaurant.Device.Packaging`](modules/restaurant.device/Restaurant.Device.Packaging) | Sürüm paketi imza doğrulaması. ABP kullanmaz; bulut, Updater ve UpdateAgent **aynı** kodu kullanır. |
| [`Restaurant.Device.Certificates`](modules/restaurant.device/Restaurant.Device.Certificates) | Kutu LAN sertifikası için ACME (Let's Encrypt) ve Cloudflare istemcileri. Yalnız bulutta yüklenir. |

### Kutu uygulamasının iç klasörleri

[`apps/Restaurant.BranchBox`](apps/Restaurant.BranchBox) içinde:

| Klasör | İçerik |
| --- | --- |
| [`Program.cs`](apps/Restaurant.BranchBox/Program.cs) | Giriş noktası. Ayarları okur, sertifikayı bağlar, şemayı kontrol eder, uygulamayı başlatır. |
| [`BranchBoxModule.cs`](apps/Restaurant.BranchBox/BranchBoxModule.cs) | Kutunun ABP modülü. Bütün servis kayıtları ve istek hattı burada. |
| [`BranchBoxOptions.cs`](apps/Restaurant.BranchBox/BranchBoxOptions.cs) | Kutunun kimliğini ve LAN'a açılan API listesini tutan ayar sınıfı. |
| [`Cloud/`](apps/Restaurant.BranchBox/Cloud) | Bulut ajanı: enrollment, heartbeat, kimlik dosyası, sürüm hedefi çekme (`Rollout/`). |
| [`Middlewares/`](apps/Restaurant.BranchBox/Middlewares) | Kutuya özel ara katmanlar. |
| [`Security/`](apps/Restaurant.BranchBox/Security) | PIN ile giriş, LAN sertifikası, sağlık kontrolleri. |
| [`Clock/`](apps/Restaurant.BranchBox/Clock) | Kutunun güvenilir saati. |
| [`Controllers/`](apps/Restaurant.BranchBox/Controllers) | Yalnız kutuda olan uçlar: giriş (`/api/branchbox/account`) ve durum (`/api/branchbox/status`). |

---

## 4. Kutunun içinde neler çalışır?

Bir kutuda iki Windows servisi ve bunların başlattığı süreçler vardır:

```text
Windows Servisleri
├── "Restaurant BranchBox"            (hesap: LocalService, az yetkili)
│     └─ Restaurant.BranchBox.Bootstrapper.exe
│           └─ releases/<sürüm>/Restaurant.BranchBox.exe   ← asıl uygulama (alt süreç)
│                 ├─ HTTPS :8443  (React arayüz + API)
│                 └─ arka plan worker'ları (senkron, heartbeat, cihaz, ...)
│
└── "Restaurant BranchBox UpdateAgent" (hesap: LocalSystem, yetkili, ağa kapalı)
      └─ gerektiğinde Restaurant.BranchBox.Updater.exe'yi çalıştırır
```

### 4.1 Bootstrapper — sabit başlatıcı

Windows servisi doğrudan uygulamayı değil, küçük ve hiç değişmeyen bir başlatıcıyı çalıştırır.
Böylece güncelleme sırasında servis tanımına dokunmak gerekmez.

- [`BranchBoxProcessWorker.ExecuteAsync`](apps/Restaurant.BranchBox.Bootstrapper/BranchBoxProcessWorker.cs#L25)
  - `active-release.json` dosyasından aktif sürümü okur.
  - `releases/<sürüm>/Restaurant.BranchBox.exe`'yi alt süreç olarak başlatır.
  - Alt sürece üç ortam değişkeni verir: ayar dosyası yolu, kapanma kanalı adı, kurulum kökü.
  - Alt süreç beklenmedik biçimde kapanırsa 5 saniye sonra yeniden başlatır.
- [`BranchBoxStartupGuard`](apps/Restaurant.BranchBox.Bootstrapper/BranchBoxStartupGuard.cs)
  - `state/update-maintenance.json` (bakım işareti) varsa hiçbir sürümü başlatmaz.
  - Bu, güncelleme yarıda kalırsa eski programın yeni şemayla açılmasını önler.
- Servis durdurulunca `StopAsync` alt sürece isimli bir kanal (named pipe) üzerinden
  "kapan" sinyali gönderir. Süre dolarsa süreci öldürür.

### 4.2 Kutu uygulaması — açılış sırası

[`Program.Main`](apps/Restaurant.BranchBox/Program.cs#L16) şu sırayla çalışır:

1. Dış ayar dosyasını ekler (`RESTAURANT_BRANCHBOX_CONFIG` → `config/appsettings.json`).
2. LAN sertifikasını Kestrel'e bağlar. Sertifika her TLS bağlantısında dosyadan okunur.
   Bu sayede yenilenen sertifika için yeniden başlatma gerekmez.
3. Windows servisi olarak çalışmayı ve olay günlüğünü ayarlar.
4. ABP modülünü yükler ([`BranchBoxModule`](apps/Restaurant.BranchBox/BranchBoxModule.cs)).
   Burada `TenantId` veya `OrganizationUnitId` boşsa uygulama **açılmaz**
   ([`BranchBoxOptions.Validate`](apps/Restaurant.BranchBox/BranchBoxOptions.cs)).
5. Veritabanı şemasını kontrol eder:
   [`DatabaseSchemaMigrator.EnsureReadyForStartupAsync`](persistence/Restaurant.Persistence/Data/DatabaseSchemaMigrator.cs#L56).
   - Veritabanı yoksa veya boşsa: ilk kurulumdur, migration'ları uygular.
   - Veritabanı dolu ve bekleyen migration varsa: **açılmayı reddeder**. Mevcut veriyi
     güncellemek Updater'ın işidir, çünkü yedek ve geri alma onda vardır.
6. Uygulamayı başlatır. Worker'lar bu noktada dönmeye başlar.

### 4.3 Arka plan worker'ları

Kutu çalışırken aşağıdaki döngüler sürekli döner. Aralıklar örnek ayar dosyasındaki
([`appsettings.json`](apps/Restaurant.BranchBox/appsettings.json)) değerlerdir.

| Worker | Görevi | Aralık |
| --- | --- | --- |
| [`BranchBoxCloudWorker`](apps/Restaurant.BranchBox/Cloud/BranchBoxCloudWorker.cs) | Enrollment ve heartbeat. Bulut saatini alır, aktivasyon durumunu öğrenir. | 1 dk |
| [`SyncEventWorker`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Events/SyncEventWorker.cs) | Kutuda yapılan satış, kasa ve stok işlemlerinin olaylarını buluta gönderir. | 5 sn |
| [`CatalogSyncWorker`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Runtime/CatalogSyncWorker.cs) | Ürün, fiyat, menü, kampanya kataloğunu çeker. | 5 dk |
| [`IdentitySyncWorker`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Runtime/IdentitySyncWorker.cs) | Kullanıcı, rol, yetki ve PIN'leri çeker. | 30 sn |
| [`ConfigurationSyncWorker`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Runtime/ConfigurationSyncWorker.cs) | Kiracı ayarlarını ve özellik değerlerini çeker. | 2 dk |
| [`DefinitionSyncWorker`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Runtime/DefinitionSyncWorker.cs) | Hammadde tanımlarını, reçeteleri, tedarikçileri ve gönderilmiş siparişleri çeker. | 2 dk |
| [`BootstrapWorker`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Bootstrap/BootstrapWorker.cs) | İlk kurulumda şubenin geçmiş verisini (başlangıç paketi) indirir ve uygular. | 30 sn |
| [`BranchCommandWorker`](modules/restaurant.sync/Restaurant.Sync.BranchBox/BranchCommands/BranchCommandWorker.cs) | Bulut portalından şubeye bırakılan stok komutlarını çeker ve uygular. | 5 sn |
| [`BranchBoxRolloutWorker`](apps/Restaurant.BranchBox/Cloud/Rollout/BranchBoxRolloutWorker.cs) | Hedef yazılım sürümünü çeker, paketi indirir ve doğrular. | ayara göre |
| [`BranchBoxLanCertificateWorker`](apps/Restaurant.BranchBox/Security/Certificates/BranchBoxLanCertificateWorker.cs) | LAN sertifikasını yeniler. | 6 sa / 5 dk |
| [`DeviceCommandWorker`](modules/restaurant.device/Restaurant.Device.BranchBox/Runtime/DeviceCommandWorker.cs) | Yazıcı, kasa çekmecesi ve ödeme cihazı komutlarını sırayla işler. | iş varsa hemen |

**Önemli kural:** Bir worker'da oluşan hata kutuyu kapatmamalıdır. .NET, yakalanmayan worker
hatasında bütün uygulamayı durdurur. Bu yüzden her worker döngüsü hatayı yakalar, loglar ve
artan beklemeyle yeniden dener. Bulut kapalıyken kutu satış yapmaya devam etmelidir.

### 4.4 Kutuda tutulan dosyalar

Kurulum kökü (örneğin `C:\ProgramData\Restaurant\BranchBox`) şöyle düzenlenir:

```text
<kök>/
├── releases/<sürüm>/        Değişmez sürüm dosyaları. Her sürüm ayrı klasörde.
├── active-release.json      Hangi sürümün aktif olduğunu gösteren işaretçi.
├── tools/
│   ├── bootstrapper/        Sabit başlatıcı.
│   ├── updater/             Güncelleme aracı.
│   └── update-agent/        Yetkili güncelleme servisi.
├── config/
│   ├── appsettings.json     Kutunun kalıcı ayarları (kiracı, şube, bulut adresi, bağlantı dizesi).
│   └── update-keys/         Paket imzasını doğrulayan AÇIK anahtarlar (<keyId>.pem).
├── identity/                Kutunun kimliği (sır içerir, izinleri kısıtlıdır).
│   ├── branchbox-identity.json   Şifreli kalıcı kimlik.
│   ├── enrollment-token.txt      Tek kullanımlık kayıt anahtarı (kayıttan sonra silinir).
│   ├── keys/                     Şifreleme anahtarları (Data Protection).
│   └── lan-cert/                 LAN sertifikası: pending/, current/, previous/.
├── data/                    Kutunun yazdığı veriler.
│   ├── state/               Saat durumu vb.
│   ├── rollout/             İndirilen paketler ve kurulum isteği.
│   └── bootstrap/           Başlangıç paketinin indirilen bölümleri; bölüm uygulanınca silinir.
├── state/                   Updater ve UpdateAgent'ın dosyaları (kutu uygulaması yazamaz).
├── backups/                 Güncelleme öncesi veritabanı yedekleri.
└── logs/
```

Kutu uygulaması `LocalService` hesabıyla çalışır ve **yalnız** `data/`, `identity/` ve `logs/`
klasörlerine yazabilir. Diğer her yer ona salt okunurdur. Yolların tek kaynağı
[`BranchBoxPaths`](apps/Restaurant.BranchBox/Cloud/BranchBoxPaths.cs) sınıfıdır. Yeni bir kalıcı
dosya eklenecekse yolu buradan, bu üç klasörden birinin altına bağlanmalıdır.

---

## 5. Kontrol mekanizması: bir isteğin yolculuğu

Terminal kutuya bir istek gönderdiğinde istek sırayla bir dizi kontrol noktasından geçer. Sıra
[`BranchBoxModule.OnApplicationInitialization`](apps/Restaurant.BranchBox/BranchBoxModule.cs#L445)
içinde tanımlıdır.

```text
Terminal isteği (HTTPS :8443)
   │
   ▼
1. ApiAllowListMiddleware ........ Bu API yolu kutuda açık mı? Değilse 404.
2. /health ....................... Sağlık kontrolü ucu (erken döner).
3. Yerelleştirme, CorrelationId, statik dosyalar, routing, güvenlik başlıkları
4. Authentication ................ Çerezden kullanıcıyı tanı.
5. BranchBoxScopeMiddleware ...... Kiracıyı, şubeyi ve yazma otoritesini SABİTLE.
6. UnitOfWork .................... Veritabanı işlem birimini aç.
7. TerminalClockMiddleware ....... Terminal kimliğini ve saat farkını kaydet.
8. DynamicClaims, Authorization .. Yetkileri güncelle ve kontrol et.
9. BranchBoxSessionPolicyMiddleware  Kullanıcı hâlâ aktif mi? Kutu çok uzun süredir çevrimdışı mı?
10. SessionLockEnforcementMiddleware Oturum kilitli mi? (423)
11. RequirePinSetupMiddleware ...... Kullanıcının PIN'i var mı? (428)
12. Auditing → Controller → AppService → Manager (iş kuralı)
```

Her adımın görevi:

### 5.1 API beyaz listesi

[`ApiAllowListMiddleware`](apps/Restaurant.BranchBox/Middlewares/ApiAllowListMiddleware.cs#L20),
[`BranchBoxOptions`](apps/Restaurant.BranchBox/BranchBoxOptions.cs) içindeki üç listeye bakar:

| Liste | Anlamı | Örnek |
| --- | --- | --- |
| `AllowedApiPrefixes` | Bu öneklerde her HTTP fiili serbest. | `/api/order/orders`, `/api/shared/cash-sessions` |
| `ReadOnlyApiPrefixes` | Yalnız `GET`/`HEAD` serbest. Yazma 404 döner. | `/api/products`, `/api/recipes`, `/api/inventory/stock-counts` |
| `AllowedApiOperations` | Tek tek izin verilen yazma işlemleri (fiil + yol). | `POST /api/inventory/goods-receipts` |

Liste **varsayılan olarak yasaklar** (default-deny). Yani yeni bir uç nokta eklenirse ve listeye
yazılmazsa kutuda sessizce 404 döner. Bu kasıtlıdır: yanlışlıkla bir yönetim ucu açılmaz.

Beyaz liste ikinci savunma hattıdır. Asıl koruma derleme zamanındadır: kutu, modüllerin yalnız
`*.BranchBox.HttpApi` projelerini referans alır. Yönetim controller'ları kutu sürecine hiç
girmez. Bunu [`BranchBoxRouteContract_Tests`](apps/Restaurant.BranchBox.Tests) testi korur; kutunun
gerçek route tablosunu okuyup yasaklı bir yazma ucu arar.

### 5.2 Kiracı ve şubenin sabitlenmesi

Bulutta kiracı, istekten (alt alan adı) çözülür. Kutuda çözülecek bir şey yoktur.
[`BranchBoxScopeMiddleware.InvokeAsync`](apps/Restaurant.BranchBox/Middlewares/BranchBoxScopeMiddleware.cs#L33)
her istekte üç şeyi ayar dosyasından sabitler:

- `ICurrentTenant` → kutunun kiracısı.
- `ICurrentOrganizationUnit` → kutunun şubesi. Veritabanı sorguları otomatik olarak bu şubeye
  daraltılır (global query filter).
- `IWriteAuthorityContext` → "bu yazma şube adına yapılıyor" bilgisi (`WriteAuthority.Branch`).

Bu tasarım sayesinde kutuda "başka kiracıya geçme" diye bir saldırı yüzeyi yoktur.

### 5.3 Giriş: PIN ile

Kutuda parola ile giriş yoktur, çünkü parola hash'leri kutuya **hiç kopyalanmaz**. Çalınan bir
kutuda parola materyali bulunmaz. Kullanıcı PIN ile girer:

- Uç nokta: [`BranchBoxAccountController.LoginAsync`](apps/Restaurant.BranchBox/Controllers/BranchBoxAccountController.cs)
  (`POST /api/branchbox/account/login`).
- Doğrulama: [`BranchBoxSignInManager.SignInWithPinAsync`](apps/Restaurant.BranchBox/Security/BranchBoxSignInManager.cs#L63).
  PIN hash'i buluttan kimlik senkronuyla gelir.
- Başarısız denemeler ve denetim kaydı **ayrı bir işlem biriminde** yazılır. Böylece hata olsa
  da kayıt kaybolmaz.
- Kutu kendi çerezini verir (`.Restaurant.BranchBox.Identity`). Yetkisiz istekte yönlendirme
  yerine 401 döner; React arayüz kendi giriş ekranını açar.

### 5.4 Oturum politikası

[`BranchBoxSessionPolicyMiddleware.InvokeAsync`](apps/Restaurant.BranchBox/Middlewares/BranchBoxSessionPolicyMiddleware.cs#L43)
her API isteğinde iki şeyi kontrol eder:

1. **Kullanıcı hâlâ aktif mi?** Bulutta işten çıkarılan kullanıcı kimlik senkronuyla kutuda da
   pasif olur. Açık oturumu bir sonraki istekte düşer (401).
2. **Kutu çok uzun süredir çevrimdışı mı?** Kimlik verisi `OfflineSessionLifetime` (varsayılan
   **7 gün**) süresinden eskiyse yeni istekler reddedilir. Gerekçe: bir haftadır merkezle
   konuşmamış kutunun kullanıcı listesine güvenilmez. Hiç senkron olmamış kutu da bu durumda
   sayılır.

Katalog eskimesi (varsayılan 24 saat) bundan farklıdır ve **satışı durdurmaz**.

### 5.5 Oturum kilidi ve PIN zorunluluğu

Bu iki ara katman `restaurant.shared` modülündendir ve bulutla ortaktır:

- [`SessionLockEnforcementMiddleware`](modules/restaurant.shared/Restaurant.Shared.AspNetCore/Middlewares/SessionLockEnforcementMiddleware.cs#L40):
  kilitli oturumda 423 döner (ekran kilidi).
- [`RequirePinSetupMiddleware`](modules/restaurant.shared/Restaurant.Shared.AspNetCore/Middlewares/RequirePinSetupMiddleware.cs#L51):
  PIN'i olmayan kullanıcıya 428 döner.

`/api/abp/application-configuration` ve `/api/branchbox/account` bu kontrollerden muaftır.
Muaf olmasaydı arayüz giriş yapmak için gereken bilgiyi alamaz ve sonsuz döngüye girerdi.

### 5.6 İş kuralı katmanı: tek yazar kuralı

İstek controller'dan AppService'e, oradan `*Manager` domain servisine gider. Burada şube için
önemli bir kural çalışır: **bir şubenin tek bir yazarı olur.** Kutu aktif olduktan sonra şubeye
bulut portalından doğrudan yazılamaz.

- Kontrol: [`BranchOperationStateManager.EnsureBranchWritesAllowedAsync`](modules/restaurant.shared/Restaurant.Shared.Domain/Organizations/BranchOperationStateManager.cs#L38).
- Kural yalnız **bulut adına** yapılan yazmalara uygulanır. Kutunun kendi yazmaları şube adına
  yürür ve geçer. Bulut kutudan gelen olayı domain'den geçmeden yansıtır (8.3); sahiplik kuralı
  yansıtmanın kendisindedir.
- Bu ayrımı [`WriteAuthorityContext`](modules/restaurant.shared/Restaurant.Shared.Domain/Authority/WriteAuthorityContext.cs)
  taşır. Kutuda 5.2'deki ara katman bunu her istekte `Branch` olarak ayarlar.

### 5.7 Revoke (kimlik iptali) sonrası iş günü

Bulut kutunun kimliğini iptal ederse kutu bunu heartbeat'te öğrenir. Kutu **açık iş gününü,
siparişleri ve kasayı tamamlayabilir**, ama yeni iş günü açamaz. Kimse satışın ortasında
kalmaz; kutu da süresiz çalışmaz.

- Kontrol: [`BranchBoxBusinessDayOpeningPolicy.EnsureCanOpenAsync`](apps/Restaurant.BranchBox/Cloud/BranchBoxBusinessDayOpeningPolicy.cs).

---

## 6. Kutunun kimliği ve yaşam döngüsü

### 6.1 Kutu kaydı bulutta nasıl tutulur?

Her kutunun bulutta bir kaydı vardır: [`BranchBox`](modules/restaurant.device/Restaurant.Device.Domain/Entities/BranchBox.cs)
entity'si. Kuralları [`BranchBoxManager`](modules/restaurant.device/Restaurant.Device.Domain/Services/BranchBoxManager.cs)
uygular. Her kutu bir kiracıya ve bir şubeye bağlıdır.

### 6.2 Durumlar

```text
 Pending ──enroll──▶ Enrolled ──paket istendi──▶ Syncing ──bulut onayladı──▶ Ready ──aktivasyon──▶ Active
    │                   │                          │                          │
    │                   └──────────────────────────┴──── hata ──▶ Failed ─────┘ (tekrar denenebilir)
    │
    └── herhangi bir anda ──▶ Revoked (kimlik iptal edildi)
```

| Durum | Anlamı |
| --- | --- |
| `Pending` | Kayıt açıldı. Kutu henüz kendini tanıtmadı. |
| `Enrolled` | Kutu kalıcı kimliğini aldı, buluta bağlanabiliyor. Şubenin yazma yetkisi henüz kutuda değil. |
| `Syncing` | Başlangıç paketi iniyor veya uygulanıyor. |
| `Ready` | Bulut, kutunun verisinin tamam olduğunu doğruladı. Aktivasyon bekleniyor. |
| `Active` | Şubenin yazma yetkisi kutuda. Satış açık. |
| `Failed` | Aktarım yetersiz bulundu. Sebep kodu kayıtlıdır. |
| `Revoked` | Kimlik iptal edildi. Kutu buluta bağlanamaz. |

Enum tanımı: [`BranchBoxStatus`](modules/restaurant.device/Restaurant.Device.Domain.Shared/Enums/BranchBoxEnums.cs).

Her kutu bu yolun tamamını izler: enrollment kutuyu `Enrolled` yapar, `Active` olmak için
geçişten (6.5) geçmek zorundadır. Aktarımsız doğrudan aktivasyon yolu yoktur.

### 6.3 Enrollment (ilk tanışma)

```text
HOST                         BULUT                              KUTU
 │ 1. Kutu kaydı oluştur      │                                   │
 │──────────────────────────▶ │ BranchBox (Pending)               │
 │ 2. Kurulum dosyasını indir │ (kimlik + bulut adresi + token)   │
 │◀────────────────────────── │                                   │
 │ 3. Dosyayı kurulum klasörüne koy; INSTALL.cmd token'ı kutuya koyar ─▶ │ identity/enrollment-token.txt
 │                            │ 4. POST .../enroll (BoxId + token)│
 │                            │ ◀──────────────────────────────── │
 │                            │ 5. Kalıcı sır (credential)        │
 │                            │ ────────────────────────────────▶ │ kiracı/şube eşleşiyor mu?
 │                            │                                   │ evet → şifreli kimlik dosyası
 │                            │                                   │        token silinir
```

- Host uçları: [`HostBranchBoxController`](modules/restaurant.device/Restaurant.Device.HttpApi/Controllers/HostBranchBoxController.cs)
  (`POST api/host/devices/branch-boxes`, `POST .../{id}/install-file`). Kurulum dosyası
  (`branchbox-install.json`) kiracı, şube ve kutu kimliğini, kiracının bulut adresini (doğrulanmış
  özel alan adı, yoksa platform alt alan adı) ve kutu `Pending` ise tek kullanımlık token'ı taşır.
  Her indirme yeni token üretir ve öncekini geçersiz kılar; token 24 saat geçerlidir.
- Bulut tarafı: [`BranchBoxAppService.EnrollAsync`](modules/restaurant.device/Restaurant.Device.Application/Services/BranchBoxAppService.cs#L100)
  → [`BranchBoxManager.EnrollAsync`](modules/restaurant.device/Restaurant.Device.Domain/Services/BranchBoxManager.cs#L112).
- Kutu tarafı: [`BranchBoxCloudAgent.EnrollAsync`](apps/Restaurant.BranchBox/Cloud/BranchBoxCloudAgent.cs#L188).
  - Cevaptaki kiracı ve şube, kutunun kendi ayarıyla eşleşmezse kimlik **kaydedilmez**.
  - Sorun olursa `identity/reprovision-required` dosyası yazılır ve kutu tekrar denemez. Bu
    durumda yeni token gerekir (bkz. [Sorun giderme](#14-sorun-giderme)).
- Kimlik dosyası: [`FileBranchBoxIdentityStore`](apps/Restaurant.BranchBox/Cloud/FileBranchBoxIdentityStore.cs).
  Sır, ASP.NET Core Data Protection ile şifrelenir. Şifreleme anahtarları (`identity/keys/`)
  Windows'ta makine düzeyinde DPAPI ile korunur. Kimliğin tek kaynağı bu dosyadır; ayar
  dosyasına asla sır yazılmaz.

Bulut, kalıcı sırrın yalnız hash'ini saklar. Bu yüzden kullanılmış bir token geri alınamaz.

### 6.4 Heartbeat

Enrollment'tan sonra kutu dakikada bir buluta heartbeat gönderir:
[`BranchBoxCloudAgent.RunOnceAsync`](apps/Restaurant.BranchBox/Cloud/BranchBoxCloudAgent.cs#L43).

Heartbeat şunları taşır: sürüm, işletim sistemi, kuyruk derinliği, terminal sayısı, katalog
tazeliği, bekleyen komut sayısı, saat durumu, aktarım ilerlemesi ve **sekiz kanalın** sağlık
raporu (bkz. [8.8](#88-heartbeat-ve-kanal-sağlığı)).

Cevaptan kutu üç şey öğrenir:

1. **Bulut saati.** Kutunun saatini düzeltmek için kullanılır ([10.1](#101-kutunun-saati)).
2. **Buluttaki durumu.** `Active` olup olmadığını kimlik dosyasına yazar
   ([`SyncActivationStateAsync`](apps/Restaurant.BranchBox/Cloud/BranchBoxCloudAgent.cs#L155)).
   Dosyaya yazılması önemlidir; yoksa her yeniden başlatmada kutu kendini aktarım bekliyor
   sanardı.
3. **İptal edildi mi?** Evet ise kimlik dosyasına iptal işareti yazılır.

Bulut tarafı: [`BranchBoxAppService.HeartbeatAsync`](modules/restaurant.device/Restaurant.Device.Application/Services/BranchBoxAppService.cs#L125)
→ [`BranchBoxManager.RecordHeartbeatAsync`](modules/restaurant.device/Restaurant.Device.Domain/Services/BranchBoxManager.cs#L434).

### 6.5 Geçiş (cutover): şubenin kutuya devredilmesi

Yeni kurulan kutu, şubenin geçmiş verisini almalı ve şubenin "yazarı" olmalıdır. Bu bir
kerelik, dikkatli bir süreçtir. Kararı iki taraf birlikte verir:

- **Kiracı (şube müdürü) onay verir:** "Bu şube, bu kutuya, şu zaman aralığında geçebilir."
  [`CutoverAuthorizationAppService.ApproveAsync`](modules/restaurant.sync/Restaurant.Sync.Application/Services/CutoverAuthorizationAppService.cs#L59)
  (`POST api/sync/cutover-authorizations`).
- **Host yürütür:** tek bir **Geçişi başlat** eylemiyle. Onay yoksa host bunu yapamaz. Eylem hem
  paket hazırlama hem aktivasyon iznini ister.

Adımlar:

```text
1. Kiracı onayı ─────────▶ CutoverAuthorization (açık; süresi yalnız başlatmada aranır)
2. Host: Geçişi başlat ──▶ Hazırlık kartında engel yok mu (aşağıda)
                           Şube bulut yazmasına KİLİTLENİR (cutover kilidi)
                           Başlangıç paketi üretilir ve onaya bağlanır
3. Kutu (otomatik) ──────▶ Kimlik kanalını sonuna kadar çalıştırır
                           Katalog kanalını sonuna kadar çalıştırır
                           Paketi indirir, doğrular, uygular
                           Buluta rapor verir
4. Bulut ────────────────▶ Raporu manifestle karşılaştırır → Ready veya Failed
5. Bulut (kendiliğinden) ▶ Ready + pakete bağlı, iptal edilmemiş onay → kutu Active olur, kilit
                           kalkar, onay tüketilir. Onayın süresi dolmuş olsa da yapılır. Denetim
                           kaydında "kendiliğinden" ve geçişi başlatan host kullanıcısı görünür.
6. Kutu ─────────────────▶ Heartbeat'te Active olduğunu öğrenir
```

İlgili kod:

| Adım | Sınıf / metot |
| --- | --- |
| Hazırlık kartı | `GET api/host/sync/bootstrap/readiness/{boxId}` (host), `GET api/sync/bootstrap/readiness/{boxId}` (kiracı) |
| Geçişi başlat | [`HostBranchBootstrapAppService.StartCutoverAsync`](modules/restaurant.sync/Restaurant.Sync.Application/Services/HostBranchBootstrapAppService.cs#L95) (`POST api/host/sync/bootstrap/start-cutover`), paket: [`BranchBootstrapPackageBuilder`](modules/restaurant.sync/Restaurant.Sync.Application/Bootstrap/BranchBootstrapPackageBuilder.cs) |
| Kutu tarafı akış | [`BootstrapOrchestrator.RunOnceAsync`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Bootstrap/BootstrapOrchestrator.cs#L69) |
| Paketi uygulama | [`BootstrapImportService`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Bootstrap/BootstrapImportService.cs), [`RowSectionImporter`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Bootstrap/RowSectionImporter.cs) |
| Bölümü diske indirme ve özet | [`BootstrapSectionStaging`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Bootstrap/BootstrapSectionStaging.cs) |
| Kök grup akışı (paket biçimi) | [`BootstrapRootGroupStream`](modules/restaurant.sync/Restaurant.Sync.Domain/Bootstrap/BootstrapRootGroupStream.cs), [`BootstrapRootGroup`](modules/restaurant.sync/Restaurant.Sync.Domain/Bootstrap/Payloads/BootstrapRootGroup.cs), tip sırası: [`BootstrapTypeOrder`](modules/restaurant.sync/Restaurant.Sync.Domain/Bootstrap/BootstrapTypeOrder.cs) |
| Parti boyutu | [`BootstrapPartitionSize`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Bootstrap/BootstrapPartitionSize.cs) |
| Parti günlüğü | [`LoggingBootstrapPartitionListener`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Bootstrap/LoggingBootstrapPartitionListener.cs) |
| Ready kararı | [`BranchBootstrapAppService.CompleteAsync`](modules/restaurant.sync/Restaurant.Sync.Application/Services/BranchBootstrapAppService.cs#L164) |
| Aktivasyon | [`BranchCutoverActivator`](modules/restaurant.sync/Restaurant.Sync.Application/Bootstrap/BranchCutoverActivator.cs): `Ready` raporundan sonra kendiliğinden; başarısız olursa kutu `Ready` kalır, sebep kutu ekranında görünür ve Geçişi başlat yeniden dener |
| İptal (yarıda kalan geçiş) | [`HostBranchBootstrapAppService.AbortCutoverAsync`](modules/restaurant.sync/Restaurant.Sync.Application/Services/HostBranchBootstrapAppService.cs#L133) — kilidi açar, gerekçe ister; `Syncing`/`Ready` kutuyu `Failed` yapar, Geçişi başlat yeni paket hazırlar |

**Hazırlık kartı.** Kiracı ve host aynı kartı görür. **Engel** varken Geçişi başlat çalışmaz ve engeli
adıyla söyler: açık sipariş, açık kasa oturumu, açık iş günü, kutu `Enrolled`/`Failed`/`Ready` değil,
şubede satışa açık ürün yok. **Uyarı** geçişi engellemez: eksi stok ayarı kapalıyken kutunun 1 adetlik
satışta "yetersiz stok" diyeceği satışa açık ürün sayısı (kutunun satıştaki stok kuralıyla sayılır).

**Paket kutuda partiler hâlinde uygulanır.** Bulut her bölümü kök grupları akışı olarak üretir:
akışın her satırı bir kök kayıt ve ona bağlı bütün kayıtlardır (sipariş, satırları, seçili
modifiyeleri, ödemeleri, sahiplik geçmişi). Paket sözleşme sürümü 2'dir; sürüm 1 paketi reddedilir.
Kutu bölümün chunk'larını `data/bootstrap/<paket>/<bölüm>/` altına indirir ve bölümün SHA-256 özetini
diskteki dosyalar üzerinden, hiçbir parti yazılmadan önce doğrular. Sonra akışı okur ve her partiyi
kendi transaction'ında yazar. Bölümün uygulanan kayıt sayısı partinin son yazımı olarak aynı
transaction'da artar; durum ucu ve heartbeat bu yüzden parti parti ilerler. Süreç kesilirse kutu
son commit edilen partiden sonrakinden devam eder. Kayıt sayısı bölüm sonunda manifestle
karşılaştırılır; tutmazsa koşu `Failed` olur, yazılmış partiler kalır.

Parti boyutu kutunun yerel ayarıdır:

```json
"BranchBox": { "Bootstrap": { "PartitionSize": "2000" } }
```

- Ayar yoksa 2.000 kök kayıt kullanılır, uyarı yazılmaz. `appsettings.json` bu ayarı içermez.
- Değer boş, sayı değil, 0 ya da negatifse kutu 2.000 kullanır ve günlüğe uyarı yazar.
- Kullanılan değer koşu başında günlüğe yazılır. Her parti commit'ten sonra bölüm, parti sırası,
  kök sayısı, kayıt sayısı ve süreyle Information düzeyinde günlüğe yazılır.

İki önemli ilke:

- **Kutu kendini hazır ilan etmez.** Yalnız ne uyguladığını bildirir. `Ready` kararını bulut
  verir. Aksi hâlde eksik veriyle şube satışa açılabilirdi.
- **Kimlik önce gelir.** Kullanıcılar gelmeden paket uygulanırsa kutu "veri tamam" görünür ama
  kimse giriş yapamazdı.

### 6.6 İptal ve kurtarma

| İşlem | Uç nokta | Ne olur? |
| --- | --- | --- |
| Revoke | `POST api/host/devices/branch-boxes/{id}/revoke` | Aktive **edilmemiş** kutunun kimliği iptal edilir. |
| Acil iptal | `.../{id}/emergency-revoke` | Aktif kutu iptal edilir (çalınma vb.). Şube `RecoveryRequired` olur. Kutu açık günü kapanana kadar satmaya devam edebilir. |
| Kurtarmayı tamamla | `.../{id}/complete-recovery` | Şubenin bulut yazması yeniden açılır. |
| Sır yenileme | `.../{id}/rotate-credential` | Kutunun kalıcı sırrı değişir, eskisi anında geçersizleşir. |

İnternetsiz çalınan bir kutu için tek gerçek koruma disk şifrelemesidir (BitLocker). Bu risk
bilinçli olarak kabul edilmiştir.

---

## 7. Kurulum

### 7.1 Geliştirme makinesinde çalıştırmak

1. Bulutu hazırla ve çalıştır:

   ```bash
   dotnet run --project apps/Restaurant.Web -- --migrate-database
   dotnet run --project apps/Restaurant.Web
   ```

2. Bulutta bir kutu kaydı aç ve host ekranından kurulum dosyasını indir (host kullanıcısıyla, bkz. 6.3).
3. [`apps/Restaurant.BranchBox/appsettings.Development.json`](apps/Restaurant.BranchBox/appsettings.Development.json)
   içine kurulum dosyasındaki `tenantId`, `organizationUnitId`, `boxId`, `cloudBaseUrl` değerlerini
   `BranchBox:TenantId`, `OrganizationUnitId`, `BoxId`, `CloudAgent:CloudBaseUrl` olarak yaz; ayrıca
   `CloudAgent:IdentityDirectory`. Bu dosya pakete **girmez**; paketteki `appsettings.json` yalnız ortak
   varsayılanları taşır.
4. Kurulum dosyasındaki `enrollmentToken` değerini `IdentityDirectory` altına `enrollment-token.txt`
   olarak koy (geliştirmede `INSTALL.cmd` çalışmadığı için bu adım elle yapılır).
5. Kutuyu çalıştır:

   ```bash
   dotnet run --project apps/Restaurant.BranchBox
   ```

   Kutu `https://localhost:8443` üzerinde açılır. Yerel veritabanı yoksa kendisi oluşturur.

Geliştirmede LAN sertifikası olarak `etc/dev-cert` altındaki mkcert sertifikası kullanılır
(bkz. [README](README.md)).

### 7.2 Sahada kurulum — ön koşullar

| Taraf | Gerekenler |
| --- | --- |
| **Kutu donanımı** | Windows (x64) mini PC, SQL Server Express, BitLocker açık disk. .NET ve PowerShell 7 kurulmasına gerek yok; paket kendi runtime'ını taşır, betikler Windows PowerShell 5.1'de çalışır. |
| **Kurulumu yapan hesap** | Yerel yönetici **ve** SQL Server'da `sysadmin` (SQL Express kurulumu, kuranı sysadmin yapar). |
| **Ağ** | Şube ağı Windows'ta **Özel** profilde olmalı; güvenlik duvarı kuralı Genel profile açılmaz. |
| **Bulut** | Kutu kaydı ve buluta yüklenmiş en az bir genel kurulum paketi. Host, kutu ekranındaki **Kurulum Paketini İndir** ile o kutuya özel zip'i alır; zip, kurulum dosyasını (`branchbox-install.json`: kimlik, bulut adresi ve `Pending` kutuda tek kullanımlık token) `INSTALL.cmd`'nin yanında taşır. |
| **Release hattı** | Genel kurulum paketi (`BranchBox-Installer-<sürüm>.zip` + `.sha256`, bkz. 7.3). İçinde imzalı sürüm paketi ve imzayı doğrulayan açık anahtar (`<keyId>.pem`) vardır. Özel anahtar **asla** kutuya ya da buluta konmaz; sürüm hazırlığı çifti ilk çalıştırmada kendisi üretir. |
| **Şube ayar dosyası (isteğe bağlı)** | `branch-settings.json`, kurulum paketindeki şablondan ([`branch-settings.template.json`](etc/branchbox/installer/branch-settings.template.json)) kopyalanır; yalnız kurulum klasörü, LAN portu ya da SQL bağlantı dizesi varsayılandan farklıysa gerekir. Kimlik alanı taşırsa ve değer kurulum dosyasındakinden farklıysa kurulum ön kontrolde durur. Kutunun `config/appsettings.json`'u bu dosyadan (yoksa varsayılanlardan) ve kurulum dosyasındaki kimlikten üretilir. |

Kurulum üç aşamadır ve hiçbiri elle doldurulan bir dosya istemez: **sürüm hazırlığı** (release
makinesinde, sürüm başına tek komut, 7.3), **buluta yükleme ve kutu paketini indirme** (host
ekranı) ve **paketi kurmak** (kutuda `INSTALL.cmd`, 7.4). Kutuya özel kimlik zip'in içindeki
kurulum dosyasından gelir, kurucu hiçbir alan doldurmaz; her adım numaralı ilerler ve bitince ya da
düştüğünde sonraki adımı söyler.

### 7.3 Paketi üretmek

Üretim paketi yalnız GitHub Actions'ta üretilir (spec 0019, ADR 0020):

1. Web ve arayüz depolarında aynı `v<sürüm>` etiketini oluşturun.
2. GitHub'da **Actions > branchbox-release > Run workflow**; "Use workflow from" alanında etiketi seçin,
   sürümü yazın. İş akışı paketi temiz koddan derler, `branchbox-release` ortamındaki secret ile imzalar
   ve `BranchBox-Installer-<sürüm>.zip` ile `.sha256`'yı etiketin Release'ine ekler. Etiket ile sürüm
   eşleşmezse ya da arayüz deposunda etiket yoksa derleme başlamadan durur.

Üretim özel anahtarı hiçbir makinede durmaz; açık yarısı depoda `etc/branchbox/keys/` altındadır ve
bulut paketi onunla doğrular. İlk kurulum ve anahtar değişimi runbook §3.1–3.2'dedir.

Geliştirme için aynı betik yerelde çalışır: `./etc/branchbox/build-installer.ps1 -Version 1.8.0`.
Geliştirme anahtar çifti `%LOCALAPPDATA%\Restaurant\BranchBox\release-keys` altındadır; yoksa ilk
çalıştırma üretir, varsa üzerine yazmaz. Bu paketleri üretim bulutu tanımaz; geliştirme bulutunda
`BranchBox:Releases:ExtraSigningKeysPath` geliştirme açık anahtarının klasörünü göstermelidir.
İsteğe bağlı girdiler: `-MinimumCurrentVersion`, `-MaximumCurrentVersion`, `-RollbackSchemaVersions`,
`-UiRepoPath` (varsayılan `../restaurant-web-ui`), `-OutputDirectory` (varsayılan
`artifacts/branchbox-installer`).

Paket hazırlandıktan sonra bulutta:

1. Paketi Release sayfasından indirin.
2. Host ekranında **Sürümler > Yeni Sürüm Yükle** ile `BranchBox-Installer-<sürüm>.zip`'i yükleyin.
   Bulut içerik listesini ve içteki sürüm paketinin imzasını doğrular; sürüm hem filo güncellemesine
   hem kutu kurulumuna açılır. Yalnız sürüm paketi yüklenirse sürüm yalnız filo güncellemesinde
   görünür.
3. **Şube kutuları > kutu > Kurulum Paketini İndir** ile sürümü seçip kutuya özel zip'i alın
   (`BranchBox-Installer-<kutu adı>-<sürüm>.zip`). `Pending` kutuda her indirme yeni token üretir ve
   önceki zip'in token'ını geçersiz kılar; zip'i kurulumdan hemen önce indirin.

[`build-installer.ps1`](etc/branchbox/build-installer.ps1) dört adımda ilerler:

1. **Girdi ve anahtar doğrulama** (derlemeden önce): sürüm biçimi, anahtar çiftinin bulunması ya da
   üretilmesi, açık anahtarın gerçekten açık ve özel anahtarın çifti olması, UI deposu, aynı sürümün
   paketinin daha önce üretilmemiş olması.
2. **Sürüm paketi:** aşağıdaki `build-package.ps1` aynen çalışır.
3. **Kurulum paketi:** başlatıcılar, şablon, sürüm paketi, araçlar, açık anahtar ve betikler bir
   klasörde toplanır; **özel anahtar taraması** (anahtar uzantılı adlar, metin dosyalarında ve imzalı
   zip'in içinde PEM başlığı) bir şey bulursa paket oluşturulmaz; her dosyanın özeti
   `package-contents.sha256`'ya yazılır.
4. **Zip ve özet:** `BranchBox-Installer-<sürüm>.zip` ve `.zip.sha256`. Son satırlar açık anahtarın
   yolunu ve buluttaki sonraki adımları sıralar.

Paket **geneldir**: bir sürüm için tek paket bütün şubelere gider; içinde şube bilgisi, token ve
özel anahtar yoktur.

```text
BranchBox-Installer-<sürüm>/
  INSTALL.cmd  UNINSTALL.cmd  README.txt  branch-settings.template.json  package-contents.sha256
  package/Restaurant.BranchBox-<sürüm>-win-x64.zip     ← imzalı sürüm paketi (filo biçimi)
  tools/bootstrapper  tools/updater  tools/update-agent
  keys/<keyId>.pem                                      ← yalnız açık anahtar
  scripts/install.ps1  uninstall.ps1  common.ps1  install-service.ps1  uninstall-service.ps1
```

Sürüm paketinin kendisini, 2. adımda [`build-package.ps1`](etc/branchbox/build-package.ps1) üretir.
Bu betik elle çalıştırılmaz: filo güncellemesi de aynı kurulum paketiyle yayınlanır; bulut, yüklenen
kurulum paketindeki sürüm paketini hem kurulum hem güncelleme için saklar. `build-package.ps1` şunları
yapar:

1. React arayüzünü (`restaurant-web-ui` deposu) **`npm run build:box` ile** derler ve pakete koyar.
2. Kutu uygulamasını, Updater'ı, Bootstrapper'ı ve UpdateAgent'ı `win-x64` için
   **self-contained** yayınlar.
3. Paketi RSA ile imzalar. Paket içinde `manifest.json`, `manifest.sig` ve `payload/` bulunur.
   `payload/trusted-keys/` depodaki bütün açık anahtarları taşır; kutu güncellemeyi sağlıklı
   bitirince bilmediği anahtarları `config/update-keys/`'e ekler (anahtar değişimi, runbook §3.2).

> **Arayüzü elle kurarken `build:box` kullanın.** Düz `npm run build`, `.env`'deki
> `VITE_APP_ENV=Cloud` değerini bundle'a gömer ve kutuya özgü her dal (`isBoxEnvironment()`)
> sessizce kapalı kalır: bağlantı yoklaması hiç çalışmaz, gösterge bulut kesilse de "ONLINE"
> der. Hata, log ya da 404 yoktur — belirti yalnızca `/api/branchbox/status` çağrısının ağ
> kaydında **hiç görünmemesidir**.

Güncelleme sınırları kurulum paketi komutuna verilir ve sürüm paketine aynen aktarılır:

```powershell
./etc/branchbox/build-installer.ps1 -Version 1.5.0 -MinimumCurrentVersion 1.4.0 `
  -RollbackSchemaVersions 20260904194920_REST295_Order_Ownership
```

MSBuild özelliği geçen bu tür komutları PowerShell'de çalıştır (Git Bash `/p:` argümanını bozar).

### 7.4 Kurulum betiği adım adım

**Kutuda (önerilen yol):**

1. Host ekranından indirilen kutuya özel zip'i kutuya taşıyın ve açın. Kurulum dosyası
   (`branchbox-install.json`) zaten `INSTALL.cmd`'nin yanındadır; zip'in bütünlüğünü kurulumun ön
   kontrolü paketin içerik listesiyle sınar.
2. Token'ın süresi dolduysa yalnız kurulum dosyasını yenileyin: kutu ekranında **Kurulum dosyasını
   indir**, inen dosyayı `INSTALL.cmd`'nin yanındakinin üzerine koyun. Kurulum klasörü, LAN portu ya
   da SQL bağlantısı varsayılandan farklıysa ayrıca `branch-settings.template.json`'ı
   `branch-settings.json` adıyla kopyalayıp değiştirin.
3. `INSTALL.cmd`'ye çift tıklayın. Önce paket dosyalarındaki "başka bilgisayardan geldi" engelini kaldırır.
   Yönetici değilseniz Windows izin ister. Betik çalıştırma izni yalnız bu işlem için verilir;
   makinenin çalıştırma ilkesi değişmez.

[`install.ps1`](etc/branchbox/installer/install.ps1) altı adımda ilerler ve bütün çıktıyı paket klasöründe
`install-<tarih>.log`'a da yazar:

| Adım | Ne yapar |
| --- | --- |
| 1. Ön kontrol | **Sisteme dokunmaz**, bütün sorunları birlikte listeler: yönetici, 64 bit, kurulum dosyası (yok, birden fazla, şube ayarıyla çelişen kimlik), ayar dosyası kuralları, paket dosyalarının özeti, sürüm paketinin imzası, SQL bağlantısı ve `sysadmin`. Uyarı (durdurmaz): ağ Genel profilde, BitLocker kapalı, şube ayarı kurulu ayardan farklı. |
| 2. Kutu ayarı | `config/appsettings.json` içeriği üretilir (Installation bölümü çıkar, Kestrel ucu Installation:LanPort'tan eklenir). Geçici dosya iş bitince silinir. |
| 3. Kurulum | Aşağıdaki motor (`install-service.ps1`) ayrı bir süreçte çalışır; çıktısı ekrana ve loga gider. |
| 4. Token | Kurulum dosyasındaki token geçici bir dosyayla kutuya konur; konduysa kurulum dosyasından silinir (kimlik değerleri yeniden kurulum için kalır). Kutunun kimliği zaten varsa token kullanılmaz. Token hiçbir çıktıya ve loga yazılmaz. |
| 5. Doğrulama | İki servis çalışıyor, `/health` `Healthy`/`Degraded`, güvenlik duvarı kuralı etkin. |
| 6. Sonraki adım | Kimlik/token durumuna göre: kurulum dosyasını indir-koy-yeniden çalıştır · bulutta `Enrolled`'ı bekle · kutu zaten kayıtlı. Terminal adresi ve QR kodu bulut kutu ekranındadır. |

Düşen adım; sebebini, bakılacak yeri, **dokunulmayacakları** (`state/update-maintenance.json`,
`identity/`) ve yeniden çalıştırmanın güvenli olup olmadığını yazar. Bağlantı dizesi hiçbir çıktıya
ve loga yazılmaz (SQL kimliğinde parola taşır). Kaldırma: `UNINSTALL.cmd` (onay ister, aşağıdaki
güvenli kaldırmayı yapar).

**Motor: `install-service.ps1` (doğrudan kullanım).** `INSTALL.cmd` bu betiği çağırır; parametreli
kullanımı da korunur. Yönetici yetkili PowerShell'de:

```powershell
./etc/branchbox/install-service.ps1 `
  -DistributionPath ./artifacts/branchbox `
  -InstallRoot C:\ProgramData\Restaurant\BranchBox `
  -PackagePath ./artifacts/branchbox/Restaurant.BranchBox-1.5.0-win-x64.zip `
  -ConfigurationPath C:\secure\branchbox-appsettings.json `
  -SigningKeyPath ./production-2026.pem `
  -EnrollmentTokenPath C:\secure\enrollment-token.txt `
  -HealthUrl https://127.0.0.1:8443/health
```

[`install-service.ps1`](etc/branchbox/install-service.ps1) sırasıyla şunları yapar:

0. Ayar dosyasını doğrular (kurulu olan varsa onu): yer tutucu, boş/geçersiz `TenantId`,
   `OrganizationUnitId`, `BoxId`, HTTPS olmayan bulut adresi, eksik bağlantı dizesi, sır anahtarı.
   Kurallar `INSTALL.cmd`'nin ön kontrolüyle paylaşılır ([`common.ps1`](etc/branchbox/installer/common.ps1));
   betik bu dosyayı yanında (pakette) ya da `installer/` altında (depoda) bulamazsa çalışmaz.
1. Kurulum klasörlerini oluşturur (4.4'teki yerleşim).
2. Çalışan servisleri durdurur.
3. `tools/` altına Bootstrapper, Updater ve UpdateAgent'ı kopyalar.
4. Ayar dosyasını `config/appsettings.json`'a kopyalar. **Varsa üzerine yazmaz.**
5. Açık anahtarı `config/update-keys/` altına ekler. Var olan anahtarlar korunur.
6. Enrollment token'ını `identity/` altına kopyalar. **Kimlik veya token zaten varsa kopyalamaz.**
   `-EnrollmentTokenPath` isteğe bağlıdır; ikisi de yoksa betik uyarır (kurulum tamamlanır, kutu
   buluta kaydolamaz; token'la betik yeniden çalıştırılır).
7. Windows olay günlüğü kaynağını oluşturur.
8. `Restaurant BranchBox` servisini kurar: hesap `LocalService`, otomatik başlangıç, çökmede
   yeniden başlatma.
9. Klasör izinlerini ayarlar: her yer okunur; `data/` ve `logs/` yazılır; `identity/` yalnız
   servis, SYSTEM ve yöneticilere açıktır. Hesaplar SID ile verilir (yerelleştirilmiş Windows).
10. SQL Server'ı hazırlar (`Updater provision-database`): veritabanını oluşturur, kutu
    (`LocalService`) ve agent (`LocalSystem`) için Windows login'i açıp `db_owner` yapar, agent'a
    `dbcreator` verir (var olan veritabanına `RESTORE`), SQL Server servis hesabına `backups/`
    yazma izni verir (`BACKUP DATABASE` dosyayı SQL Server süreci yazar). Bu adım olmadan servis
    veritabanına bağlanamaz ve ilk kurulum geri alınır; bağlantı dizesi SQL kimlik doğrulaması
    kullanıyorsa login'ler atlanır ve o login'in yetkisi kurulumu yapanın sorumluluğundadır.
11. Güvenlik duvarında LAN portuna (`HealthUrl` portu, varsayılan 8443) Etki Alanı/Özel profilde
    gelen kuralı açar; Genel profilde bağlantı varsa uyarır.
12. Updater ile ilk kurulumu yapar (`apply`): paketi doğrular, sürümü açar, servisi başlatır ve
    sağlık kontrolü yapar.
13. `Restaurant BranchBox UpdateAgent` servisini kurar (`LocalSystem`) ve başlatır.

Betik tekrar çalıştırılabilir; mevcut kimlik ve ayarları bozmaz.

**Araçlar sürüm paketiyle güncellenmez.** Filo güncellemesi yalnız `releases/<sürüm>`'ü değiştirir;
`tools/` altındaki bootstrapper, updater ve UpdateAgent ancak bu betik yeniden çalıştırılınca
yenilenir. Updater'da yapılan bir düzeltmenin (ör. süre sınırları) sahadaki kutulara ulaşması için
betik güncel dağıtımla yeniden çalıştırılmalıdır.

**İlk kurulumda LAN sertifikası.** Kutunun henüz yönetilen (bkz. §9) ya da elle kurulmuş sertifikası
yoksa açılışta kendinden imzalı **geçici** bir çift üretir (`identity/lan-cert/bootstrap/`). Bu
olmasaydı updater'ın `https://127.0.0.1:8443/health` kontrolü TLS kuramaz ve ilk kurulum her zaman
geri alınırdı; sertifikayı getirecek enrollment ise ancak kutu çalışırken yürür. Geçici çift aday
sırasında en sondadır: gerçek sertifika geldiği an yeniden başlatmadan onun yerini alır. Bu sürede
terminal tarayıcıları uyarı gösterir.

### 7.5 Kurulumdan sonra ne olur?

```text
Servis başlar → Bootstrapper → Kutu uygulaması açılır
   → Veritabanı boş: migration'lar uygulanır
   → Bulut ajanı: token ile enrollment → kimlik dosyası yazılır, token silinir
   → Heartbeat başlar; kutu bulutta "çevrimiçi" görünür
   → Host "Geçişi başlat" deyince aktarım başlar → Ready → kendiliğinden Active
   → Katalog, kimlik, ayar, reçete kanalları düzenli çalışır
```

### 7.6 Kontrol listesi

İlk üç kontrolü `INSTALL.cmd`'nin 5. adımı kendisi yapar; motoru doğrudan kullandıysanız elle:

```powershell
Get-Service "Restaurant BranchBox", "Restaurant BranchBox UpdateAgent"   # ikisi de Running
curl.exe -k https://127.0.0.1:8443/health                                # Healthy/Degraded
Get-NetFirewallRule -Name RestaurantBranchBox-Https                      # Enabled: True
```

- Bulutta kutu `Enrolled` veya `Active` görünüyor mu?
- `GET /api/branchbox/status` (kutuda) bulut bağlantısını ve katalog tazeliğini gösteriyor mu?
- Terminal tarayıcısında bulut kutu ekranındaki terminal adresi (QR kodu) açılıyor mu?
- Geçişten önce **hazırlık kartı** (6.5) temiz mi? Kart şubede satışa açık ürün yoksa geçişi durdurur;
  eksi stok ayarı (`Inventory.AllowNegativeStock`) kapalıyken kutunun "yetersiz stok" diyeceği ürün
  sayısını uyarı olarak gösterir. Uyarıyı kapatmak için açılış sayımı yapın ya da eksi stok ayarını açın.
- Kutunun hataları olay günlüğünde `.NET Runtime` kaynağındadır (bkz. runbook §1), `Restaurant
  BranchBox` kaynağı bootstrapper'ındır.

Kaldırma: [`uninstall-service.ps1`](etc/branchbox/uninstall-service.ps1) varsayılan olarak yalnız
servisleri ve güvenlik duvarı kuralını siler, hiçbir dosyaya dokunmaz. SQL login'leri ve
veritabanı da yerinde kalır. `-RemoveApplicationFiles` verilirse yalnız değiştirilebilir
uygulama dosyalarını siler; veri, kimlik, ayar, yedek ve loglar kalır.

---

## 8. Senkronizasyon

### 8.1 Temel kurallar

1. **Bağlantıyı her zaman kutu başlatır.** Bulut kutuya hiçbir zaman istek atmaz. Kutu "çeker"
   (pull) veya "gönderir" (push).
2. **Her kanal kutunun kimlik sırrıyla doğrulanır.** Kiracı ve şube, istek gövdesinden değil
   buluttaki kutu kaydından okunur.
3. **Her veri türünün tek bir sahibi vardır.** Katalog bulutundur, satış şubenindir.
4. **Tekrar zarar vermez.** Aynı işlem iki kez gelirse ikincisi etkisiz kalır (idempotency).

### 8.2 Kanallar tablosu

| Kanal | Yön | Uç nokta | Model | Kutu tarafı | Bulut tarafı |
| --- | --- | --- | --- | --- | --- |
| Satış, kasa ve stok işlemleri | Kutu → Bulut | `api/sync/events` | Olay outbox'ı + yansıtma | [`SyncEventDispatchService`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Events/SyncEventDispatchService.cs) | [`SyncEventAppService`](modules/restaurant.sync/Restaurant.Sync.Application/Services/SyncEventAppService.cs) |
| Katalog | Bulut → Kutu | `api/sync/catalog` | Delta / change-feed | [`CatalogSyncService`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Runtime/CatalogSyncService.cs) | [`CatalogSyncAppService`](modules/restaurant.sync/Restaurant.Sync.Application/Services/CatalogSyncAppService.cs) |
| Kimlik | Bulut → Kutu | `api/sync/identity` | Kullanıcı delta + yetki tam ayna | [`IdentitySyncService`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Runtime/IdentitySyncService.cs) | [`IdentitySyncAppService`](modules/restaurant.sync/Restaurant.Sync.Application/Services/IdentitySyncAppService.cs) |
| Yapılandırma | Bulut → Kutu | `api/sync/configuration` | Tam ayna + özet | [`ConfigurationSyncService`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Runtime/ConfigurationSyncService.cs) | [`ConfigurationSyncAppService`](modules/restaurant.sync/Restaurant.Sync.Application/Services/ConfigurationSyncAppService.cs) |
| Tanım, reçete ve satınalma | Bulut → Kutu | `api/sync/definitions` | Tam ayna, parçalı (sipariş yalnız eklenir) | [`DefinitionSyncService`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Runtime/DefinitionSyncService.cs) | [`DefinitionSyncAppService`](modules/restaurant.sync/Restaurant.Sync.Application/Services/DefinitionSyncAppService.cs) |
| Başlangıç paketi | Bulut → Kutu | `api/sync/bootstrap` | Materyalize paket (bir kez) | [`BootstrapOrchestrator`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Bootstrap/BootstrapOrchestrator.cs) | [`BranchBootstrapAppService`](modules/restaurant.sync/Restaurant.Sync.Application/Services/BranchBootstrapAppService.cs) |
| Bulut → şube komutları | Bulut → Kutu | `api/sync/branch-commands` | Kalıcı komut kuyruğu | [`BranchCommandExecutionService`](modules/restaurant.sync/Restaurant.Sync.BranchBox/BranchCommands/BranchCommandExecutionService.cs) | [`BranchCommandAppService`](modules/restaurant.sync/Restaurant.Sync.Application/Services/BranchCommandAppService.cs) |
| Heartbeat | Kutu → Bulut | `api/devices/branch-boxes/heartbeat` | Anlık durum | [`BranchBoxCloudAgent`](apps/Restaurant.BranchBox/Cloud/BranchBoxCloudAgent.cs) | [`BranchBoxAppService`](modules/restaurant.device/Restaurant.Device.Application/Services/BranchBoxAppService.cs) |
| Yazılım hedefi | Bulut → Kutu | `api/devices/branch-boxes/desired-state` | Hedef durum | [`BranchBoxRolloutService`](apps/Restaurant.BranchBox/Cloud/Rollout/BranchBoxRolloutService.cs) | [`BranchBoxRolloutAgentAppService`](modules/restaurant.device/Restaurant.Device.Application/Services/BranchBoxRolloutAgentAppService.cs) |
| LAN sertifikası | İki yönlü | `api/devices/branch-boxes/certificate` | CSR → sertifika | [`BranchBoxLanCertificateService`](apps/Restaurant.BranchBox/Security/Certificates/BranchBoxLanCertificateService.cs) | [`BranchBoxCertificateAgentAppService`](modules/restaurant.device/Restaurant.Device.Application/Services/BranchBoxCertificateAgentAppService.cs) |

Her kanalın kutu tarafında aynı üçlü vardır: bir **Worker** (zamanlayıcı döngü), bir **Service**
(tek turun işi: `RunOnceAsync`) ve bir **Http…Client** (HTTP çağrısı). Gelen veriyi yerel
veritabanına yazan sınıflar `*SnapshotApplier` adını taşır.

### 8.3 Satışın buluta gidişi (olay outbox'ı → yansıtma)

En önemli akış budur. Kutuda satılan her şey buluta ulaşmalı ve bulutta kutudaki hâliyle durmalıdır.
Ayrıntılı kurallar: [SYNC-EVENTS.md](modules/restaurant.sync/SYNC-EVENTS.md).

```text
KUTU                                                          BULUT
Terminal: "sipariş aç"
  │
  ▼
OrderAppService.CreateAsync   [BranchOperation]
  │  1. BranchOperationTimeInterceptor işlem zamanını kutu saatinden kurar
  │  2. Sipariş yerel DB'ye yazılır
  │  3. SyncEventCaptureInterceptor kayıttan önce siparişin son hâlini
  │     olay olarak yazar (akış sırası + şube sırası)
  ▼
Yerel DB: Orders + Sync_EventOutboxes  (ikisi AYNI transaction'da)
  │
  │  SyncEventWorker (5 sn'de bir)
  ▼
SyncEventDispatchService.RunOnceAsync
  │  her akışın en eski olayını gönderir ──── POST api/sync/events ────▶ SyncEventAppService.SubmitAsync
  │                                                                      │ 1. Kutu sırrını doğrula
  │                                                                      │ 2. Kiracı/şubeyi kutu kaydından al
  │                                                                      │ 3. Zarfı ve gövdeyi oku (sürüm, eksik alan)
  │                                                                      │ 4. Gelen kutusuna yaz (tekrarı önler)
  │                                                                      │ 5. SyncEventProjector kaydı aynen yazar
  │  ◀──────────────────────────── kabul / geçici red / kalıcı red ──────┘
  ▼
Kabul: olay gönderildi, akışın sıradaki olayı gider
Geçici red: bekle, tekrar dene (15 sn'den 15 dk'ya)
Kalıcı red: o akış durur, öteki akışlar gider; kanal sağlığında dead-letter sayılır
```

Sınıflar:

- **İşaretleme:** Zamanını kutu saatinden alması gereken her AppService metodu
  [`[BranchOperation]`](modules/restaurant.shared/Restaurant.Shared.Domain/Sync/BranchOperationAttribute.cs)
  taşır: sipariş (16), kasa oturumu (3), iş günü (2) ve envanter (15). İşaret yakalamayı açmaz; olay,
  yukarı akan bir kayıt değişince işaretten bağımsız yakalanır.
- **Yakalama:** [`SyncEventCaptureInterceptor`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Events/SyncEventCaptureInterceptor.cs).
  Başlangıç paketi ve aşağı kanallar yazarken olay yazılmaz.
- **Gönderim:** [`SyncEventDispatchService.RunOnceAsync`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Events/SyncEventDispatchService.cs).
  Sıra akış başınadır: aynı kaydın sonraki olayı öncekinden önce gitmez. Kapanmış kasa oturumu ve
  iş günü olayı şubenin önceki olaylarını bekler.
- **Yansıtma:** [`SyncEventAppService`](modules/restaurant.sync/Restaurant.Sync.Application/Services/SyncEventAppService.cs)
  ve [`SyncEventProjector`](modules/restaurant.sync/Restaurant.Sync.Domain/Events/SyncEventProjector.cs).
  Bulut iş kuralı, fiyat, vergi, maliyet ve yetki çalıştırmaz: satırın değerleri, stok kararı ve
  denetim alanları kutudan geldiği gibi yazılır. Stok hareketi bulutta malzeme bakiyesine uygulanır;
  bakiye eksiye düşse de hareket yazılır. Yansıtma sırasında yan etkili yerel işleyiciler (mutfak
  fişi, satıştan stok tüketimi) çalışmaz: tüketim kutunun gönderdiği stok hareketinden gelir.

Bulut kutudan komut almaz: eski komut ucu (`api/sync/commands`) spec 0014'te silindi ve komut
gönderen eski kutu 404 alır.

### 8.4 Katalog ve kimlik kanalları

**Katalog** (ürün, varyant, fiyat, barkod, menü, kampanya, modifiye, departman, masa):

- Kutu kataloğu **salt kopya** olarak tutar. Veri domain metotlarıyla değil, alan alan yazılır.
  İş kuralları bulutta zaten uygulanmıştır; kutuda tekrar uygulamak merkezde geçerli bir kaydın
  şubede reddedilmesine yol açabilirdi.
- Silinen kayıt kutuda fiziksel olarak silinmez, "silindi" işaretlenir. Böylece açık adisyondaki
  satır bozulmaz.
- Yazan sınıf: [`CatalogSnapshotApplier.ApplyAsync`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Runtime/CatalogSnapshotApplier.cs#L52).
- Her sipariş açıldığı andaki katalog sürümüyle damgalanır
  ([`BranchBoxCatalogVersionProvider`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Runtime/BranchBoxCatalogVersionProvider.cs)).

**Kimlik** (kullanıcılar, roller, yetkiler, şube atamaları, PIN hash'leri):

- Kullanıcılar delta olarak gelir. Rol ve yetki kümesi her seferinde **tam** gelir, çünkü ABP'nin
  bu tablolarında "ne zaman değişti" bilgisi yoktur.
- Kapsam: kutunun şubesi ve üst birimleri. Böylece bölge müdürü de şubede giriş yapabilir.
- Kutu kullanıcıyı silmez, pasifleştirir. Böylece geçmiş kayıtların izi kırılmaz.
- Yazan sınıf: [`IdentitySnapshotApplier.ApplyAsync`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Runtime/IdentitySnapshotApplier.cs#L64).
- Aralığı kısadır (30 sn), çünkü gecikmenin sonucu "işten çıkarılan kullanıcının giriş yapabilmesi"dir.

**Change-feed (değişiklik akışı):** Katalog ve kimlik için yeni ve daha güvenilir yol. Bulutta
bir kayıt değiştiğinde, aynı transaction içinde bir `SyncChangeOutbox` sinyali yazılır. Bulut
worker'ları ([`SyncChangeFeedProjectorWorker`](modules/restaurant.sync/Restaurant.Sync.Application/ChangeFeed/SyncChangeFeedProjectorWorker.cs))
bu sinyali her kutu için sıra numaralı bir akışa çevirir. Kutu kaldığı sıra numarasını
gönderir ve yalnız sonrasını alır. Boşluk görülürse tam snapshot alır. Ayrıntı:
[CHANGE-FEED.md](modules/restaurant.sync/CHANGE-FEED.md). Kiracı bazında bayrakla açılır
(bkz. [13](#13-açmakapama-anahtarları)).

### 8.5 Yapılandırma ve tanım kanalları (ayna)

Bu iki kanal delta değil, **tam ayna** kullanır:

- Kutu elindeki verinin SHA-256 özetini gönderir.
- Bulut aynı özeti hesaplarsa "değişmedi" der ve veri gönderilmez.
- Özet farklıysa tam kopya gelir. Kutu kendi kopyasını buna eşitler (fazlalığı siler).

Neden ayna? ABP, bir ayar varsayılana döndürülünce satırı siler. Geride "değişti" sinyali
kalmaz. Tam ayna bu durumu doğal olarak yakalar.

- Yapılandırma: [`ConfigurationSnapshotApplier`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Runtime/ConfigurationSnapshotApplier.cs#L75).
  Ayarları `ISettingManager` üzerinden yazar, repository ile değil; yoksa önbellek eski kalırdı.
  Ayrıntı: [CONFIGURATION-SYNC.md](modules/restaurant.sync/CONFIGURATION-SYNC.md).
- Tanım/reçete: [`DefinitionSnapshotApplier`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Runtime/DefinitionSnapshotApplier.cs#L46).
  Veri 512 KiB'lık parçalarla gelir. Bütün parçalar ve özet doğrulanmadan hiçbir şey yazılmaz.
  Aynı kanal kiracının tedarikçilerini, tedarikçi-hammadde fiyatlarını ve şubenin gönderilmiş
  satınalma siparişlerini de taşır. **Sipariş istisnadır:** kutuda yoksa eklenir, varsa hiç
  değiştirilmez. Gönderimden sonra siparişin yazarı şubedir (mal kabul, kapanış, iptal); kanal
  bu yazmaları geri alamaz.
  Ayrıntı: [DEFINITION-SYNC.md](modules/restaurant.sync/DEFINITION-SYNC.md).

### 8.6 Başlangıç paketi (bootstrap)

Yeni kutunun şubenin geçmişini alması içindir. Veritabanının kopyası **değildir**; yalnız o
kiracı ve şubeye ait, bağımlılıkları tamamlanmış kayıtlardan oluşan bir pakettir.

- Hangi tablonun pakete gireceğine bir kayıt defteri karar verir:
  [`BootstrapSectionRegistry`](modules/restaurant.sync/Restaurant.Sync.Domain/Bootstrap/BootstrapSectionRegistry.cs).
  Sınıflandırılmamış tablo pakete **giremez** ve test kırılır.
- Sınıflar: `Required` (zorunlu), `Optional`, `DependencyOnly`, `Excluded` (asla),
  `ExternalChannel` (başka kanal taşır: kimlik ve katalog).
- Operasyonel geçmiş penceresi varsayılan 12 aydır. Katalog ve reçete tam taşınır.
- Kayıt kimlikleri, denetim alanları ve silinme durumları korunur.
- Satırlar EF metadata'sı üzerinden taşınır
  ([`BootstrapRowSerializer`](modules/restaurant.sync/Restaurant.Sync.Domain/Bootstrap/BootstrapRowSerializer.cs)).

Gerekçe kaydı: [BOOTSTRAP-SCOPE.md](modules/restaurant.sync/BOOTSTRAP-SCOPE.md).

### 8.7 Bulut portalından şubeye komut

Aktif kutusu olan şubede stok işlemi (mal kabul, sayım, transfer vb.) bulut portalından
yapılırsa, bulut bunu kendi veritabanına **yazmaz**. Tek yazar kutudur. Bunun yerine:

```text
Bulut portalı ─▶ BranchCommand kuyruğu (bulut DB)
                        │
Kutu: BranchCommandWorker ── PullAsync ──▶ komutu alır
      BranchCommandExecutionService:
        - zarfı doğrular (kiracı, şube, süre, hash)
        - aktörün yetkisini kutuda yeniden kontrol eder
        - işlemi yerelde uygular + inbox'a yazar (tek transaction); işlemin olayı
          merkez komutunun kimliğini taşır (CausationId)
        - sonucu buluta bildirir
      Olay normal olay outbox'ı yoluyla buluta gider
Bulut ─▶ komutu ancak bu olay yansıtılınca "tamamlandı" sayar
```

- Kutu: [`BranchCommandExecutionService.RunOnceAsync`](modules/restaurant.sync/Restaurant.Sync.BranchBox/BranchCommands/BranchCommandExecutionService.cs#L47),
  komut listesi: [`InventoryBranchCommandRegistry`](modules/restaurant.sync/Restaurant.Sync.BranchBox/BranchCommands/InventoryBranchCommandRegistry.cs).
- Bulut: [`BranchCommandAppService`](modules/restaurant.sync/Restaurant.Sync.Application/Services/BranchCommandAppService.cs)
  (`EnqueueAsync`, `PullAsync`, `ReportOutcomeAsync`).
- Bayrak: `Sync.InventoryCommandRoutingEnabled` (varsayılan kapalı).
- Satınalma siparişi: gönderilmiş siparişi kapatma ve iptal etme aktif kutulu şubede bu yoldan
  gider (`Inventory.ClosePurchaseOrder`, `Inventory.CancelPurchaseOrder`). Bulut doğrudan yazmayı
  reddeder. Siparişte teslim alınmış mal varsa iptal kutuda reddedilir ve komut buluta
  "reddedildi" olarak döner. Gönderim öncesi işlemler (hazırlama, onay, gönderim) bulutta kalır.
  Ayrıntı: [INVENTORY-AUTHORITY.md](modules/restaurant.inventory/INVENTORY-AUTHORITY.md).

### 8.8 Heartbeat ve kanal sağlığı

Heartbeat sekiz kanal için kısa bir sağlık raporu taşır: katalog, kimlik, yapılandırma, tanım,
stok komutları, yazılım, sertifika ve başlangıç kurtarma. Her kanalın raporunu bir
"katkıcı" sınıf üretir ([`BranchBoxHeartbeatChannelContributors`](apps/Restaurant.BranchBox/Cloud/BranchBoxHeartbeatChannelContributors.cs)).

Bulut her kutu ve kanal için bir satır tutar
([`BranchBoxChannelHealth`](modules/restaurant.device/Restaurant.Device.Domain/Entities/BranchBoxChannelHealth.cs)).
Durum saklanmaz, okuma anında hesaplanır
([`BranchBoxChannelHealthEvaluator`](modules/restaurant.device/Restaurant.Device.Domain/ChannelHealth/BranchBoxChannelHealthEvaluator.cs)):

```text
Unknown → Blocked → Failed → Stale → CatchingUp → Healthy
```

Hedef bilgisi kutudan değil, bulutun kendi kaynağından alınır. Kutunun "ben güncelim" demesine
güvenilmez.

Kutunun kendi ekranı için durum ucu: [`BranchBoxStatusController`](apps/Restaurant.BranchBox/Controllers/BranchBoxStatusController.cs)
(`GET /api/branchbox/status`). Bulut bağlantısı, bekleyen komut sayısı, katalog/ayar/tanım
tazeliği, kutu saati ve aktivasyon durumu buradan okunur.

---

## 9. Güncelleme, filo dağıtımı ve sertifika

### 9.1 Güncelleme nasıl yapılır? (Updater)

Kutu yazılımı kendi dosyalarını değiştirmez. Her sürüm ayrı klasöre açılır ve bir işaretçi
dosyası (`active-release.json`) değiştirilir. Bu işi
[`BranchBoxUpdateCoordinator`](apps/Restaurant.BranchBox.Updater/BranchBoxUpdateCoordinator.cs) yapar.

Updater komutları: `create-package`, `verify`, `apply`, `rollback`.

`apply` adımları ([`ApplyAsync`](apps/Restaurant.BranchBox.Updater/BranchBoxUpdateCoordinator.cs#L46)):

```text
Downloaded → Verified → Staged → BackedUp → Migrated → Activated → Healthy
```

1. **Verified:** İmza, payload hash'i, sürüm aralığı ve açık kasa kontrol edilir. Bunlar servis
   **durdurulmadan önce** yapılır; reddedilecek bir güncelleme için satış kesilmez.
2. **Staged:** Paket `releases/<sürüm>/` altına açılır.
3. Bakım işareti (`state/update-maintenance.json`) yazılır, servis durdurulur.
4. **BackedUp:** SQL Server yedeği alınır ve doğrulanır.
5. **Migrated:** Hedef migration'a kadar şema güncellenir.
6. **Activated:** İşaretçi yeni sürüme çevrilir, servis başlatılır.
7. **Healthy:** `/health` kontrol edilir. Başarısızsa işaretçi ve veritabanı yedeği geri alınır.

Her adım bir günlüğe (journal) yazılır. Elektrik kesilirse aynı komut kaldığı yerden devam eder.

Çıkış kodları sözleşmedir: **0** sağlıklı, **3** açık kasa yüzünden ertelendi, **4** başarısız
ve geri alındı, **1** başarısız ve güvenli dönüş yok.

`rollback` ([`RollbackAsync`](apps/Restaurant.BranchBox.Updater/BranchBoxUpdateCoordinator.cs#L204))
yalnız bir önceki sürüme döner.

### 9.2 Filo dağıtımı (rollout)

Bulut kutuya "şunu kur" diye komut göndermez. Her kutu için bir **hedef durum** tutar
([`BranchBoxDesiredState`](modules/restaurant.device/Restaurant.Device.Domain/Entities/BranchBoxDesiredState.cs)).
Kutu bu hedefi çeker.

```text
Release hattı: paketi imzala
      │
      ▼
Host: POST api/host/devices/branch-box-releases  (bulut imzayı doğrular)
Host: plan aç + başlat (halka halka: Canary → Early → General)
      │
      ▼
Bulut: kutunun hedef durumunu yazar
      │
Kutu (LocalService): BranchBoxRolloutService.RunOnceAsync
      │  hedefi çeker → paketi indirir (kaldığı yerden) → özet + imza + uyumluluk doğrular
      │  data/rollout/apply-request.json yazar       ← kutu KURMAZ, yalnız istek bırakır
      ▼
UpdateAgent (LocalSystem): UpdateAgentProcessor.RunOnceAsync
      │  isteği okur → paketi KENDİ klasörüne kopyalar → imzayı yeniden doğrular
      │  bakım penceresini bekler (varsayılan 03:00–05:00)
      │  Updater apply çalıştırır → sonucu data/rollout/apply-status.json'a yazar
      ▼
Kutu: sonucu buluta bildirir → Healthy / RolledBack / Failed / Blocked
```

- Kutu: [`BranchBoxRolloutService.RunOnceAsync`](apps/Restaurant.BranchBox/Cloud/Rollout/BranchBoxRolloutService.cs#L75).
- Agent: [`UpdateAgentProcessor.RunOnceAsync`](apps/Restaurant.BranchBox.UpdateAgent/UpdateAgentProcessor.cs#L75),
  bakım penceresi: [`MaintenanceWindow`](apps/Restaurant.BranchBox.UpdateAgent/MaintenanceWindow.cs).
- Bulut: [`BranchBoxRolloutManager`](modules/restaurant.device/Restaurant.Device.Domain/Rollout/BranchBoxRolloutManager.cs),
  [`HostBranchBoxRolloutAppService`](modules/restaurant.device/Restaurant.Device.Application/Services/HostBranchBoxRolloutAppService.cs).

**Neden iki servis?** Kutu servisi internete açıktır ve az yetkilidir. Kurulum ise yüksek yetki
ister (servis durdurmak, veritabanı geri yüklemek). Bu yetki ağa açık olmayan ayrı bir servise
verilir. Agent kutunun isteğine güvenmez, her şeyi kendisi yeniden doğrular.

**Otomatik durdurma:** Açık halkalarda başarısızlık oranı eşiği (varsayılan %20) aşarsa plan
durur. Kuruluma başlamamış kutuların hedefi geri çekilir.

**Güvenlik zorunlu sürüm:** Bir sürüm "güvenlik zorunlu" işaretlenirse altındaki her kutu hemen
hedef alır. Bu hedef bakım penceresini beklemez. Açık kasa kontrolü yine geçerlidir. Senkron
kesilmez.

Operasyon adımları: [REST-331 runbook](etc/branchbox/REST-331-fleet-rollout-runbook.md) §3–§8.

### 9.3 LAN sertifikası

Terminaller kutuya HTTPS ile bağlanır. Bunun için kutunun geçerli bir sertifikası olmalıdır.

```text
Kutu: ECDSA anahtar üretir (identity/lan-cert/pending/) — anahtar kutudan ÇIKMAZ
Kutu ── CSR ──▶ Bulut: POST api/devices/branch-boxes/certificate
Bulut: BranchBoxCertificateIssuanceWorker (dakikada bir)
       ACME (Let's Encrypt) DNS-01 → Cloudflare TXT kaydı
       Cloudflare A kaydı: b-<12 hex>.<zone> → kutunun özel LAN IP'si
Kutu ◀── sertifika ── Bulut
Kutu: anahtar eşleşmesi + zincir/ad/süre + loopback TLS el sıkışması kontrolü
      → identity/lan-cert/current/ (eskisi previous/'a)
```

- Kutu: [`BranchBoxLanCertificateService.RunOnceAsync`](apps/Restaurant.BranchBox/Security/Certificates/BranchBoxLanCertificateService.cs#L125).
- Sunulan sertifikayı seçen: [`BranchBoxCertificateProvider`](apps/Restaurant.BranchBox/Security/BranchBoxCertificateProvider.cs).
  Sıra: `current` → `previous` → elle kurulmuş dosya (`BranchBox:CertificatePath`).
- Bulut: [`BranchBoxCertificateIssuanceWorker`](modules/restaurant.device/Restaurant.Device.Certificates/BranchBoxCertificateIssuanceWorker.cs),
  [`AcmeClient`](modules/restaurant.device/Restaurant.Device.Certificates/Acme/AcmeClient.cs),
  [`CloudflareDnsClient`](modules/restaurant.device/Restaurant.Device.Certificates/Cloudflare/CloudflareDnsClient.cs).

Kutu adı opaktır (`b-<özet>`), kiracı veya şube adı taşımaz. Sertifikalar herkese açık
kayıtlarda (Certificate Transparency) yayımlandığı için bu, müşteri listesinin açığa çıkmasını
önler.

Sertifika yoksa kutu yine açılır ama TLS veremez. Durum `/health`'te görünür.

---

## 10. Saat, cihazlar ve sağlık kontrolleri

### 10.1 Kutunun saati

Satış zamanını kutu belirler. İşletim sistemi saati yanlış olabilir veya geri alınabilir. Bu
yüzden [`BranchBoxClock`](apps/Restaurant.BranchBox/Clock/BranchBoxClock.cs) kendi saatini tutar:

- Her heartbeat'te bulut saatini alır ve gidiş-dönüş süresinin yarısıyla düzeltir
  ([`Synchronize`](apps/Restaurant.BranchBox/Clock/BranchBoxClock.cs#L76)).
- Zamanı bu noktadan monoton bir sayaçla ilerletir. İşletim sistemi saati geri alınsa bile
  kutunun saati geri gitmez; uyarı ve log üretir.
- Durumu `data/state/clock-state.json`'a yazar; yeniden başlatmada korunur.
- Terminallerin saat farkını [`TerminalClockMiddleware`](apps/Restaurant.BranchBox/Middlewares/TerminalClockMiddleware.cs#L43)
  ölçer. Fark satışı durdurmaz, yalnız raporlanır.
- Varsayılan kapalıdır (`BranchBox:Clock:Enabled`).

### 10.2 Cihazlar (yazıcı, kasa çekmecesi, ödeme)

Cihaz işleri bir kuyruktan yürür:

- Kuyruk: [`DeviceCommandQueue`](modules/restaurant.device/Restaurant.Device.Domain/Services/DeviceCommandQueue.cs)
  (`EnqueueAsync`, `ClaimNextAsync`, `CompleteAsync`, `FailAsync`).
- İşleyen: [`DeviceCommandProcessor.ProcessNextAsync`](modules/restaurant.device/Restaurant.Device.BranchBox/Runtime/DeviceCommandProcessor.cs#L60).
- Sürücü arayüzleri: [`IPrinterAdapter`](modules/restaurant.device/Restaurant.Device.BranchBox/Adapters/IPrinterAdapter.cs),
  [`ICashDrawerAdapter`](modules/restaurant.device/Restaurant.Device.BranchBox/Adapters/ICashDrawerAdapter.cs),
  [`IPaymentTerminalAdapter`](modules/restaurant.device/Restaurant.Device.BranchBox/Adapters/IPaymentTerminalAdapter.cs).
  Geliştirme için simülatörler `Adapters/Simulation` altındadır.
- Tekrar politikası komut türüne bağlıdır: [`DeviceCommandRetryPolicy`](modules/restaurant.device/Restaurant.Device.BranchBox/Runtime/DeviceCommandRetryPolicy.cs).

İlke: teslim "en az bir kez + tekrar ayıklama"dır. **Ödemede belirsiz sonuç otomatik tekrar
edilmez**; yoksa müşteriden iki kez çekilebilirdi. Ödeme kaydı yalnız cihazdan kesin onay
gelince oluşur.

`DeviceCommand` tablosu ortak şemadadır ama yalnız kutuda dolar; bulutta boş kalır.

### 10.3 Sağlık kontrolleri

`/health` ucu şu kontrolleri birleştirir:

| Kontrol | Sınıf | Ne zaman uyarır? |
| --- | --- | --- |
| LAN sertifikası | [`BranchBoxCertificateHealthCheck`](apps/Restaurant.BranchBox/Security/BranchBoxCertificateHealthCheck.cs) | Yok veya 14 günden az kaldı → Degraded; süresi doldu → Unhealthy |
| Kimlik tazeliği | [`BranchBoxIdentityFreshnessHealthCheck`](apps/Restaurant.BranchBox/Security/BranchBoxIdentityFreshnessHealthCheck.cs) | Kullanıcı listesi eskidi |
| Saat | [`BranchBoxClockHealthCheck`](apps/Restaurant.BranchBox/Clock/BranchBoxClockHealthCheck.cs) | Saat sapması veya geri sıçrama |

Updater güncelleme sonrası bu ucu kontrol eder. Sağlıksız sonuç geri almaya yol açar.

---

## 11. Kim ne yapar?

### 11.1 İnsanlar

| Rol | Görevleri |
| --- | --- |
| **Release sorumlusu** | Paketi üretir ve özel anahtarla imzalar. Özel anahtarı güvenli yerde saklar. |
| **Host operatörü** (biz) | Kutu kaydını açar, kurulum dosyasını indirir, kutuyu kurar, geçişi (Geçişi başlat) yürütür, sürüm yükler ve dağıtır, arıza çözer, acil iptal yapar. |
| **Kiracı yöneticisi** | Katalog, fiyat, reçete, kullanıcı ve ayarları bulutta yönetir. Özellik bayraklarını açar. |
| **Şube müdürü** | Geçiş için onay verir (hangi kutu, ne zaman). Günü kapatır. Yarıda kalan geçişi iptal edebilir. |
| **Kasiyer / garson** | Terminalden PIN ile girer, satış yapar. İnternet kesintisinde bir şey yapması gerekmez. |

Kural: **host yürütür, kiracı izin verir.** Şubenin yazmaya kapanması kiracının ticari kararıdır;
teknik yürütme host'undur. Onaysız aktivasyon yapılamaz.

### 11.2 Programlar

| Program | Sorumluluğu | Yapamadıkları |
| --- | --- | --- |
| Bulut (`Restaurant.Web`) | Tüm veri, yönetim, kutudan gelen olayların yansıtılması, kutu kaydı, rollout, sertifika verme | Kutuya bağlanamaz; yalnız kutunun isteklerine cevap verir |
| Kutu uygulaması | Satış, şube operasyonları, senkron, paket indirme, CSR üretme | Kendi güncellemesini kuramaz; yönetim uçları yoktur |
| Bootstrapper | Aktif sürümü başlatmak, çökünce yeniden başlatmak | Bakım işareti varken başlatmaz |
| UpdateAgent | Paketi yeniden doğrulayıp Updater'ı çalıştırmak | Ağa çıkmaz, bulutla konuşmaz |
| Updater | Yedek, migration, sürüm değişimi, geri alma | Açık kasa varken kurulum yapmaz |

---

## 12. Web projesiyle ilişki

| Konu | Bulut (`Restaurant.Web`) | Kutu (`Restaurant.BranchBox`) |
| --- | --- | --- |
| İş modülleri | Hepsi, tam yüzeyle (`*.HttpApi`) | Hepsi, daraltılmış yüzeyle (`*.BranchBox.HttpApi`) |
| Veritabanı | SQL Server, tüm kiracılar | SQL Server, tek kiracı + tek şube |
| Şema | `WebDbContext` + ortak migration'lar | **Aynı** `WebDbContext` + **aynı** migration'lar |
| Kiracı çözümü | Alt alan adı / özel alan adı | Ayar dosyasından sabit |
| Giriş | Parola, OpenIddict, çerez | Yalnız PIN, kutunun kendi çerezi |
| Onboarding | Var | Yok |
| Arayüz | Razor + React (`/app`) | Yalnız React (`/app`) |
| Senkron tarafı | Uç noktalar (`Sync.HttpApi`, `Device.HttpApi`), olay yansıtma, change-feed üretimi, sertifika verme | Worker'lar ve istemciler (`Sync.BranchBox`, `Device.BranchBox`) |
| Özel ara katmanlar | `TenantResolutionGuard`, `CurrentOrganizationUnit`, `OnboardingEnforcement` | `ApiAllowList`, `BranchBoxScope`, `BranchBoxSessionPolicy`, `TerminalClock` |

Bulutta yalnız bulutun işi olan arka plan işleri çalışır: change-feed üretimi
([`SyncChangeFeedProjectorWorker`](modules/restaurant.sync/Restaurant.Sync.Application/ChangeFeed/SyncChangeFeedProjectorWorker.cs)),
change-feed temizliği
([`SyncChangeFeedRetentionWorker`](modules/restaurant.sync/Restaurant.Sync.Application/ChangeFeed/SyncChangeFeedRetentionWorker.cs))
ve sertifika verme ([`BranchBoxCertificateIssuanceWorker`](modules/restaurant.device/Restaurant.Device.Certificates/BranchBoxCertificateIssuanceWorker.cs)).
Change-feed sinyalini yakalayan `SyncChangeOutboxCaptureInterceptor` yalnız bulutta kayıtlıdır
([`WebModule.ConfigureEfCore`](apps/Restaurant.Web/WebModule.cs)); kutuya eklenseydi inen veri
tekrar buluta gönderilecek bir sinyal üretirdi.

Yeni bir migration iki uygulamayı birden etkiler. Bulutta açılışta uygulanır. Kutuda ise
Updater'ın `Migrated` adımında uygulanır.

---

## 13. Açma/kapama anahtarları

Davranış değiştiren her yenilik **varsayılan kapalı** gelir. Açma sırası genellikle şudur:
migration → veri hazırlığı (backfill) → gözlem → bayrak.

### Kiracı ayarları (bulutta değerlendirilir)

| Ayar | Ne açar? |
| --- | --- |
| `Sync.ConfigurationSyncEnabled` | Yapılandırma kanalı. |
| `Sync.DefinitionSyncEnabled` | Tanım/reçete kanalı. |
| `Sync.CatalogChangeFeedEnabled` | Katalog için change-feed (yoksa eski zaman damgası yolu). |
| `Sync.IdentityChangeFeedEnabled` | Kimlik için change-feed. |
| `Sync.InventoryCommandRoutingEnabled` | Bulut portalındaki stok işlemlerini kutuya komut olarak yönlendirir. |
| `Sync.CutoverAuthorizationLifetimeInHours` | Geçiş onayının yeni geçiş başlatmak için geçerlilik süresi. |
| `Devices.Rollout.Enabled` | Kutuların yazılım hedefi çekmesi. Kapatmak geri alma yoludur. |
| `Devices.Rollout.MaintenanceWindowStart/End` | Bakım penceresi (kiracı saat diliminde). |
| `Devices.Certificates.Enabled` | Yönetilen LAN sertifikası. |

### Uygulama ayarları (ayar dosyası)

| Nerede | Ayar | Anlamı |
| --- | --- | --- |
| Bulut | `BranchBox:Releases:SigningKeysPath` | Paket doğrulama açık anahtarları; varsayılan `branchbox-keys` (depodaki `etc/branchbox/keys/` derleme çıktısına kopyalanır). Elle değiştirilmez. |
| Bulut | `BranchBox:Releases:ExtraSigningKeysPath` | Yalnız geliştirme: yerelde imzalanan paketler için ek açık anahtar klasörü. Üretimde boş. |
| Bulut | `BranchBox:Certificates:*` | ACME ve Cloudflare yapılandırması. |
| Kutu | `BranchBox:CloudAgent:Enabled` + `CloudBaseUrl` | Buluta bağlan. Kapalıysa bütün senkron kanalları durur. |
| Kutu | `BranchBox:CommandSync:Enabled` | Satış, kasa ve stok olaylarını buluta gönder (bölüm adı komut yolundan kalmıştır). |
| Kutu | `BranchBox:Clock:Enabled` | Kutu saat otoritesi. |
| Kutu | `BranchBox:OfflineSessionLifetime` | Çevrimdışı oturum süresi (varsayılan 7 gün). |

---

## 14. Sorun giderme

| Belirti | Olası sebep | Ne yapılır? |
| --- | --- | --- |
| Kutu açılmıyor: "bekleyen migration var" | Mevcut veritabanı eski sürümde. Kutu bilerek kendi kendini güncellemez. | Updater `apply` ile güncelle. Geliştirmede: `dotnet run --project apps/Restaurant.BranchBox -- --migrate-database`. |
| Kutu açılmıyor: `TenantId`/`OrganizationUnitId` hatası | Ayar dosyası eksik. | `config/appsettings.json`'ı doldur. |
| Servis çalışıyor ama uygulama başlamıyor | `state/update-maintenance.json` var (güncelleme yarıda kalmış). | İşareti **elle silme**. Aynı Updater komutunu tekrar çalıştır; kaldığı yerden devam eder. |
| Kutu buluta hiç kaydolmuyor | Token yok, yanlış veya kullanılmış. `identity/reprovision-required` dosyası olabilir. | Bulutta yeni token üret, servisi durdur, işareti ve eski token'ı sil, kurulumu yeni token'la tekrar çalıştır. |
| Bulut kapalıyken loglarda bağlantı hataları | Normal. Worker'lar hatayı yakalar ve bekleyerek tekrar dener. | Kutu satışa devam etmeli. Kapanıyorsa bir worker hatayı yakalamıyordur; bu bir hatadır. |
| Kullanıcı 401 alıyor: "çevrimdışı süre doldu" | Kutu 7 günden uzun süredir kimlik senkronu yapamadı. | İnternet bağlantısını düzelt. Kimlik senkronu dönünce düzelir. |
| Kutuda bir API 404 dönüyor | Uç nokta beyaz listede değil veya yönetim ucu (kutuda yok). | [`BranchBoxOptions`](apps/Restaurant.BranchBox/BranchBoxOptions.cs) listelerini kontrol et. Yönetim işi bulutta yapılır. |
| Kullanıcı 428 alıyor | PIN tanımlı değil. | PIN bulutta tanımlanır; kimlik senkronuyla kutuya iner. |
| Terminaller bağlanamıyor | Sertifika süresi dolmuş, ad uyuşmuyor veya DNS özel IP döndürmüyor. | `/health`'e bak. [Runbook §10](etc/branchbox/REST-331-fleet-rollout-runbook.md) kurtarma adımları. |
| Satış buluta gitmiyor | Kutuda `CommandSync:Enabled` kapalı, bir olay akışı kalıcı retle durmuş ya da bulut olayı bekletiyor. | Bulutta kutunun stok komutları kanalının sağlığına (bekleyen ve dead-letter sayısı, hata kodu) ve `Sync_Exceptions` kayıtlarına bak. Kutu durum ucunun komut alanları her zaman 0'dır. |
| Güncelleme `Scheduled`'da kalıyor | Bakım penceresi dışında veya kasa açık. | Pencere ayarını ve kasanın gece kapanıp kapanmadığını kontrol et. |

Kutu logları: Windows Olay Görüntüleyicisi → Uygulama → `Restaurant BranchBox` ve
`Restaurant BranchBox UpdateAgent` kaynakları.

---

## 15. Buradan sonra nereye bakmalı?

| Soru | Kaynak |
| --- | --- |
| Bu karar neden böyle alındı? | [ADR.md](ADR.md) → "ŞUBE KUTUSU" bölümü ve karar günlüğü |
| Nasıl çalıştırırım / paketlerim? | [README.md](README.md) |
| Sürüm dağıtımı, geri alma, sertifika operasyonu | [REST-331 runbook](etc/branchbox/REST-331-fleet-rollout-runbook.md) |
| Geri alma tatbikatı | [REST-318 drill](etc/branchbox/REST-318-rollback-drill.md) |
| Başlangıç paketine hangi tablo neden girer? | [BOOTSTRAP-SCOPE.md](modules/restaurant.sync/BOOTSTRAP-SCOPE.md), [BOOTSTRAP-VOLUME.md](modules/restaurant.sync/BOOTSTRAP-VOLUME.md) |
| Change-feed ayrıntısı | [CHANGE-FEED.md](modules/restaurant.sync/CHANGE-FEED.md) |
| Yapılandırma aynası | [CONFIGURATION-SYNC.md](modules/restaurant.sync/CONFIGURATION-SYNC.md) |
| Reçete/tanım aynası | [DEFINITION-SYNC.md](modules/restaurant.sync/DEFINITION-SYNC.md) |
| Stok yazma otoritesi | [INVENTORY-AUTHORITY.md](modules/restaurant.inventory/INVENTORY-AUTHORITY.md) |
| Geliştirirken düşülen tuzaklar | [CLAUDE.md](CLAUDE.md) → "Sık çarpılan tuzaklar" |

### Kodu okumaya nereden başlamalı?

Yeni başlayan biri için önerilen okuma sırası:

1. [`BranchBoxOptions`](apps/Restaurant.BranchBox/BranchBoxOptions.cs) — kutunun kim olduğu ve neyi açtığı.
2. [`BranchBoxModule`](apps/Restaurant.BranchBox/BranchBoxModule.cs) — neyin kaydedildiği ve istek hattı.
3. [`Program`](apps/Restaurant.BranchBox/Program.cs) — açılış sırası.
4. [`BranchBoxCloudAgent`](apps/Restaurant.BranchBox/Cloud/BranchBoxCloudAgent.cs) — enrollment ve heartbeat.
5. [`SyncEventCaptureInterceptor`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Events/SyncEventCaptureInterceptor.cs) →
   [`SyncEventDispatchService`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Events/SyncEventDispatchService.cs) →
   [`SyncEventAppService`](modules/restaurant.sync/Restaurant.Sync.Application/Services/SyncEventAppService.cs) — satışın buluta yolculuğu.
6. [`CatalogSyncService`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Runtime/CatalogSyncService.cs) — bir çekme kanalının tipik yapısı.
7. [`BootstrapOrchestrator`](modules/restaurant.sync/Restaurant.Sync.BranchBox/Bootstrap/BootstrapOrchestrator.cs) — ilk kurulum aktarımı.
8. [`BranchBoxManager`](modules/restaurant.device/Restaurant.Device.Domain/Services/BranchBoxManager.cs) — kutunun buluttaki yaşam döngüsü.
