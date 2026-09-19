# REST-331 — Filo yazılım dağıtımı runbook'u

Buluttan şube kutusu (BranchBox) filosuna yazılım sürümü dağıtmanın, izlemenin, geri almanın ve
arızadan kurtarmanın operasyon rehberi. Mimari gerekçeler `ADR.md` → *Filo yazılım rollout'u*
bölümünde; burada yalnız **ne yapılır, neye bakılır**.

> **LAN sertifikası rotasyonu §10'da** (REST-331 Faz 4). Kiracıda açılana kadar sertifika
> REST-307'deki dosya tabanlı yolla yönetilir; açıldıktan sonra da o yol yedek olarak kalır.

---

## 1. Bileşenler ve dosyalar

| Bileşen | Nerede | Hesap | Görevi |
| --- | --- | --- | --- |
| Bulut rollout yönetimi | `api/host/devices/branch-box-*` | Host kullanıcı | Sürüm yükleme, plan, atama, uyum raporu |
| Kutu uçları | `api/devices/branch-boxes/desired-state*`, `…/releases/{id}/package` | Kutu kimlik sırrı | Hedef çekme, paket indirme, sonuç bildirme |
| `Restaurant BranchBox` | `tools/bootstrapper` + `releases/<sürüm>` | LocalService | Satış; hedefi çeker, paketi indirir ve doğrular, **kurmaz** |
| `Restaurant BranchBox UpdateAgent` | `tools/update-agent` | LocalSystem | İsteği okur, paketi kendi dizinine kopyalayıp yeniden doğrular, updater'ı çalıştırır |
| Updater | `tools/updater` | (agent'ın çağırdığı süreç) | Yedek, migration, aktivasyon, sağlık kontrolü, geri dönüş |

| Dosya | Yazan | Anlamı |
| --- | --- | --- |
| `data/rollout/rollout-state.json` | Kutu | Kutunun bildiği son teslimat (sıra, hedef, durum, son çekiş) |
| `data/rollout/packages/*.zip(.partial)` | Kutu | İndirilen paket; `.partial` kaldığı yerden sürer |
| `data/rollout/apply-request.json` | Kutu | Agent'a kurulum isteği (her başarılı çekişte tazelenir) |
| `data/rollout/apply-status.json` | Agent | İsteğin sonucu; kutu buluta bildirir |
| `state/update-agent/update-agent.json` | Agent | Agent journal'ı (kutu yazamaz) |
| `state/update-agent/packages/*.zip` | Agent | Doğrulanan ve kurulan KOPYA |
| `state/update-state.json` | Updater | Faz journal'ı ve son hata |
| `state/update-maintenance.json` | Updater | Bakım işareti — varken bootstrapper hiçbir sürümü başlatmaz. **Elle silinmez.** |
| `active-release.json` | Updater | Aktif sürüm göstergesi |

Olay günlüğü kaynakları: `Restaurant BranchBox`, `Restaurant BranchBox UpdateAgent`
(Windows → Uygulama günlüğü).

---

## 2. Ön koşullar

**Bulut**

1. `BranchBox:Releases:SigningKeysPath` → release hattının PUBLIC anahtarlarının dizini
   (`<keyId>.pem`). Boşsa yükleme `Devices:Rollout:SigningKeysNotConfigured` ile reddedilir.
2. Önde ters vekil varsa istek gövdesi sınırı paket boyutuna (≤ 512 MiB) açılmalı; uygulama
   ucu kendi sınırını zaten açar.
3. Kiracı bayrağı `Devices.Rollout.Enabled` **varsayılan kapalı**. Kapalıyken kutu hiçbir hedef
   (güvenlik hedefi dâhil) almaz — geri alma yolu budur.
4. Bakım penceresi: `Devices.Rollout.MaintenanceWindowStart` / `…End` (varsayılan 03:00–05:00),
   kiracının `Abp.Timing.TimeZone` saat diliminde. Başlangıç = bitiş **kapalı** sayılır.

**Kutu**

1. `install-service.ps1` agent servisini kurar ve başlatır (LocalSystem, otomatik başlangıç,
   çökmede yeniden başlatma). Kurulumdan sonra iki servisin de çalıştığını doğrula:

   ```powershell
   Get-Service "Restaurant BranchBox", "Restaurant BranchBox UpdateAgent"
   ```

2. `config/update-keys/<keyId>.pem` paketi imzalayan anahtarı içermeli; yoksa kutu ve agent
   paketi `Rollout:SigningKeyMissing` ile reddeder.
3. Kutu kendini güncelleyebilmek için yazılım kanalını raporlamalı (REST-331 sonrası sürüm).
   REST-331 öncesi kutu uyum raporunda `canSelfUpdate=false` görünür → §7.6.

---

## 3. Sürüm yayınlama

1. Paketi üret ve imzala (`README.md` → *BranchBox package…*):

   ```powershell
   ./etc/branchbox/build-package.ps1 -Version 1.6.0 -PrivateKeyPath C:\secure\private.pem `
     -SigningKeyId production-2026 -MinimumCurrentVersion 1.5.0
   ```

   Çıktıda `tools/update-agent` dâhil üç araç self-contained yayınlanır.
2. Buluta yükle: `POST api/host/devices/branch-box-releases` (multipart, `package`, isteğe bağlı
   `isSecurityRequired`, `notes`). İmza, payload hash'i ve manifest bulutta updater'la aynı
   kodla doğrulanır; sürüm alanları manifestten okunur.
3. Red kodları: `InvalidPackage` (imza/hash/manifest — ayrıntı sunucu günlüğünde),
   `ReleaseVersionExists` (aynı sürüm ikinci kez yüklenemez), `PackageTooLarge`.

---

## 4. Kademeli dağıtım

1. **Halkaları belirle.** Yeni kutu `General` doğar. Pilot/test şubelerini erken halkaya al:
   `PUT api/host/devices/branch-boxes/{id}/ring` → `Canary` / `Early`.
2. **Planı aç:** `POST api/host/devices/branch-box-rollouts` (`releaseId`, isteğe bağlı
   `scopeTenantId`, `failureThresholdPercent` varsayılan 20, isteğe bağlı `applyDeadline`).
   Kapsamı çakışan açık plan varsa `OverlappingPlan` döner.
3. **Başlat:** `…/{id}/start` → yalnız Canary halkası hedef alır. Cevaptaki
   `lastMaterialization` kimin neden atlandığını söyler: `alreadyCurrent`, `direct`
   (doğrudan/güvenlik ataması), `incompatible` (sürüm aralığı dışında ya da bilinmiyor),
   `noAgent` (kendini güncelleyemez).
4. **Gözle:** `…/{id}` → `progress` (atanan / bekleyen / uygulanıyor / sağlıklı / başarısız);
   kutu ayrıntısı `…/{id}/assignments`; olaylar `…/audit-logs?rolloutPlanId=`.
   Kanal sağlığında (REST-330) yazılım kanalı hedefe yetişene kadar `CatchingUp` görünür.
5. **İlerlet:** `…/{id}/advance` → sonraki halka. Son halkadan sonra plan `Completed`.
   İlerletmeden önce eşik değerlendirilir; aşılmışsa halka AÇILMAZ, plan durur.
6. **Otomatik durdurma:** açık halkalarda başarısız/geri alınmış/engellenmiş kutu oranı eşiğe
   ulaşınca plan `Halted` olur; kuruluma başlamamış kutuların hedefi geri çekilir, başlamış
   olanlara dokunulmaz. Neden `audit-logs`'ta (`PlanHalted`, `automatic`).
7. **Sürdür:** sebep anlaşıldıysa `…/{id}/resume` (gerekçe zorunlu); geri çekilen kutular yeni
   sırayla yeniden hedef alır. **Duraklat** (`…/pause`) eşik değildir, gerekçe isteğe bağlıdır.
8. **İptal:** `…/{id}/cancel` (gerekçe zorunlu) — bekleyen hedefler geri çekilir.

**Tek kutu:** `PUT api/host/devices/branch-boxes/{id}/desired-state` doğrudan atama yapar ve
planlardan önce gelir; `…/desired-state/clear` hedefi kaldırır (kutu kurulu sürümde kalır).

---

## 5. Güvenlik açısından zorunlu sürüm

1. Sürümü zorunlu işaretle: yüklerken `isSecurityRequired=true` ya da sonradan
   `PUT api/host/devices/branch-box-releases/{id}/security-required` (gerekçe zorunlu).
2. **Asgari güvenli sürüm** = zorunlu işaretli, geri çekilmemiş en yüksek sürüm. Ayrı ayar yok.
3. Etkisi: altındaki her kutu (kendini güncelleyebiliyorsa) hemen `Security` kaynaklı hedef alır;
   bu hedef **bakım penceresini beklemez**, açık kasa kontrolü yine geçerlidir. **Senkron kesilmez.**
   Filo taraması sırasında çevrimdışı olan kutu hedefi ilk çekişinde alır.
4. Hedef asgari sürümün kendisidir; kutu o pakete uyumsuzsa asgarinin üstündeki en düşük uyumlu
   sürüm. Uyumlu yol hiç yoksa kutu atanmaz ve uyum raporunda kalır → §7.5.
5. **Uyum raporu:** `GET api/host/devices/branch-box-rollouts/compliance` — asgari sürümün
   altındaki kutular, `canSelfUpdate`, atanan hedef ve son durum.
6. Asgari sürümün altındaki bir sürüm artık plana/kutuya atanamaz (`BelowMinimumVersion`).

---

## 6. Kutu durumları

| Durum | Anlamı | Ne yapılır |
| --- | --- | --- |
| `Pending` | Yeni teslimat alındı | — |
| `Downloading` | Paket iniyor (kaldığı yerden sürer) | Uzun sürüyorsa şube hattını kontrol et |
| `Validating` | Özet + imza + uyumluluk | — |
| `Scheduled` | İstek bırakıldı; pencere/agent bekleniyor ya da açık kasa yüzünden ertelendi | Pencere ayarını ve kasanın gece kapanıp kapanmadığını kontrol et |
| `Applying` | Agent updater'ı çalıştırıyor | — |
| `Healthy` | Hedef sürüm çalışıyor | — |
| `RolledBack` | Kurulum başarısız, önceki sürüm geri yüklendi; **yeniden denenmez** | §7.1 |
| `Failed` | İndirme/özet hatası (yeniden denenir) ya da güvenli dönüş yapılamadı (`Updater:Failed`) | §7.2 |
| `Blocked` | Kendiliğinden düzelmez: imza, anahtar, uyumsuz sürüm, geçersiz istek | §7.3 |

Hata kodları: `Rollout:*` (paket), `Agent:*` (istek/agent), `Updater:RolledBack`,
`Updater:Failed`. Serbest metin buluta gitmez; ayrıntı kutunun olay günlüğündedir.

---

## 7. Geri dönüş ve elle kurtarma

### 7.1 Otomatik geri dönüş (`RolledBack`)

Updater yeni sürüm sağlık kontrolünü geçemezse pointer'ı ve veritabanı yedeğini geri alır;
agent `Updater:RolledBack` bildirir, plan eşiği değerlendirir. Yapılacak:

1. Nedeni oku: kutuda `state/update-state.json` → `lastError`; olay günlüğü.
2. Sürüm sorunluysa **geri çek** (`…/branch-box-releases/{id}/withdraw`): planlar durur, bekleyen
   hedefler çekilir. Geri çekmek otomatik eski sürüme dönüş DEĞİLDİR.
3. Kutu yerel bir sebeple düştüyse düzelt, sonra aynı kutuya yeni teslimat ver (hedefi temizle →
   yeniden ata). Aynı sıra ikinci kez uygulanmaz; yeni sıra gerekir.

### 7.2 `Updater:Failed` — güvenli dönüş yapılamadı

Kutu büyük olasılıkla **satış yapamıyor**: bakım işareti duruyor, servis kapalı.

1. `state/update-state.json` → `phase` ve `lastError`'a bak.
2. Updater'ı aynı paketle elle sürdür (journal kaldığı fazdan devam eder). Paket agent'ın
   kopyasıdır; agent bu sonuçta kopyayı bilerek SAKLAR:

   ```powershell
   $root = "C:\ProgramData\Restaurant\BranchBox"
   & "$root\tools\updater\Restaurant.BranchBox.Updater.exe" apply `
     --package "$root\state\update-agent\packages\<paket>.zip" --root $root `
     --health-url https://127.0.0.1:8443/health
   ```

   Kopya yoksa `data/rollout/packages/` altındaki paketi kullan; updater o zaman yeni bir
   journal açar ve baştan doğrular.
3. İlerlemiyorsa önceki sürüme dön (yalnız hemen önceki sürüm; REST-318 tatbikatı):

   ```powershell
   & "$root\tools\updater\Restaurant.BranchBox.Updater.exe" rollback --root $root `
     --health-url https://127.0.0.1:8443/health
   ```

4. **`state/update-maintenance.json`'ı elle SİLME** — eski binary'nin yeni şemayla açılmasını
   engelleyen tek kilittir. Komutlar başarıyla bitince kendileri kaldırır.
5. Kutu yeni sürümle ayağa kalktıysa bir sonraki çekişte kendini `Healthy` bildirir.

### 7.3 `Blocked`

| Kod | Sebep | Çözüm |
| --- | --- | --- |
| `Rollout:SigningKeyMissing` | Paketi imzalayan anahtar kutuda yok | Anahtarı `config/update-keys/<keyId>.pem` olarak ekle (yeniden kurulum betiği mevcut anahtarları korur), sonra yeni teslimat |
| `Rollout:SignatureInvalid` | İmza/payload bozuk | Sürümü geri çek; paket hattını incele |
| `Rollout:Incompatible` | Kutu sürümü paket aralığı dışında ya da eski sürüme düşüş | Uygun `MinimumCurrentVersion` aralıklı sürüm yayınla ya da elle kur |
| `Rollout:VersionMismatch` | Manifest sürümü hedefle tutmuyor | Paket hattı hatası; sürümü geri çek |
| `Agent:InvalidRequest` / `Agent:PackageMissing` | İstek dosyası geçersiz ya da paket yok | Kutu günlüğüne bak; yeni teslimat ver |

### 7.4 `Scheduled`'da takılı kalan kutu

- Pencere hiç açılmıyor mu (başlangıç = bitiş, yanlış saat dilimi)?
- Kasa gece kapanmıyor mu? Açık kasa kurulumu her pencerede erteler (`Deferred`) — kasiyere
  günü kapattır. Acilse sürümü güvenlik zorunlu yap (pencereyi atlar, kasayı atlamaz).
- Kutu çevrimdışı mı? İsteğin geçerliliği 24 saattir; tazelenmeyen istek kurulmaz (geri çekilmiş
  olabilecek bir sürümü kurmamak için). Bağlantı gelince kendiliğinden sürer.
- Agent servisi çalışıyor mu? `Get-Service "Restaurant BranchBox UpdateAgent"`.

### 7.5 Uyumlu yükseltme yolu olmayan kutu

Uyum raporunda `targetVersion` boş kalır. Ara sürüm yayınla (`MinimumCurrentVersion` kutunun
sürümünü kapsasın) — politika açıkken her yeni sürüm kaydı filoyu yeniden tarar — ya da elle kur.

### 7.6 Kendini güncelleyemeyen kutu (`canSelfUpdate=false`)

REST-331 öncesi sürüm: hedef çekmez, agent'ı yoktur. `install-service.ps1` ile güncel dağıtımı
kur (agent servisi de kurulur); sonraki güncellemeler buluttan gelir.

---

## 8. Açılış sırası (pilot)

1. Migration `REST331_BranchBoxRollout` uygulanmış; `SigningKeysPath` ayarlı.
2. Pilot kutu güncel dağıtımla kurulu; iki servis çalışıyor; uyum raporunda `canSelfUpdate=true`.
3. Pilot kiracıda `Devices.Rollout.Enabled=true`; pencere ayarları kontrol edildi.
4. Pilot kutuyu `Canary` yap, küçük eşikli (ör. %50) plan aç, başlat.
5. Kutuda sırayla gör: `Downloading → Validating → Scheduled` → pencerede `Applying → Healthy`.
6. **Gerçek kutuda en az bir kez dene:** başarılı güncelleme; sağlık hatası → `RolledBack` ve
   planın durması; açık kasa → `Scheduled`'da kalması; kurulum sırasında elektrik kesintisi →
   agent'ın sürdürmesi (REST-318 tatbikatının `--pause-after-phase` sınırları kullanılabilir).
7. Ancak bundan sonra diğer halkalar / kiracılar.

---

## 9. Doğrulama kaydı

**2026-09-18, geliştirme makinesi (temiz VM değil):**

| Kontrol | Sonuç |
| --- | --- |
| UpdateAgent `win-x64` self-contained yayın | Geçti — 79,1 MB; exe, `hostfxr.dll`, `hostpolicy.dll`, `coreclr.dll`, `Restaurant.Device.Packaging.dll` |
| Gerçek imza zinciri | Geçti — `create-package` ile imzalanan paket `verify`'dan ve agent'ın kendi doğrulamasından geçti |
| Agent → gerçek updater süreci | Geçti — agent paketi kendi dizinine kopyalayıp doğruladı, updater'ı çalıştırdı; updater yapılandırma olmadığı için 1 ile çıktı ve agent bunu `Failed` / `Updater:Failed` olarak journal'a ve durum dosyasına yazdı. (Duman testinden sonra agent, bu sonuçta kopyayı elle kurtarma için SAKLAYACAK şekilde değiştirildi; birim testiyle sabit.) |
| Aynı isteğin tekrarı | Geçti — agent yeniden başlatıldı, updater ikinci kez çağrılmadı |
| Otomatik testler | Updater 42, UpdateAgent 37, BranchBox 187, Device 207, Sync 232 — hepsi geçti |

**Yapılmadı:** SQL Server'lı, servisleri kurulu gerçek bir kutuda uçtan uca güncelleme
(yedek/migration/aktivasyon/geri dönüş, `Deferred` ve `RolledBack` çıkış kodları). REST-318
tatbikatıyla aynı engel: bu makinede temiz VM yok. §8 adım 6 pilot öncesi zorunludur.

---

## 10. LAN sertifikası (Faz 4)

**Akış:** kutu ECDSA P-256 anahtar üretir (`identity/lan-cert/pending/`) → CSR'ı
`POST api/devices/branch-boxes/certificate` ile gönderir → bulut worker'ı (dakikada bir) ACME
DNS-01 siparişini Cloudflare TXT kaydıyla tamamlar ve kutunun özel IPv4 adresine A kaydı yazar →
kutu sertifikayı çeker, anahtar/zincir/ad/süreyi doğrular, loopback'te TLS el sıkışmasıyla sınar ve
`identity/lan-cert/current/`'e geçirir. Önceki çift `previous/`'ta kalır.

**Bulut yapılandırması** (`BranchBox:Certificates`):

| Anahtar | Not |
| --- | --- |
| `Zone` | Kutu adlarının alt bölgesi (ör. `box.gustoerp.com`). Boşsa özellik kapalı. |
| `Acme:DirectoryUrl` | Varsayılan Let's Encrypt **staging**. Üretime geçiş bilinçli karar. |
| `Acme:AccountKeyPem` | ECDSA P-256 hesap anahtarı (sır). `openssl ecparam -name prime256v1 -genkey -noout \| openssl pkcs8 -topk8 -nocrypt` |
| `Acme:ContactEmail` | Sona erme uyarıları. |
| `Cloudflare:ApiToken` | YALNIZ kutu bölgesinde `Zone.DNS:Edit`. Kiracı alan adlarına yetkisi olmasın. |
| `Cloudflare:ZoneId` | Kutu bölgesinin kimliği. |

**Kutu yapılandırması** (`BranchBox:Certificates`, isteğe bağlı): `LanAddress` (birden çok ağ
kartında şart), `RenewBeforeDays` (30), `IdlePollInterval` (6 sa), `PendingPollInterval` (5 dk).

**Açma sırası:** migration `REST331_BranchBoxLanCertificate` → bulut yapılandırması (önce staging) →
pilot kiracıda `Devices.Certificates.Enabled=true` → kutunun kanal raporunda `CertificateRotation`
yetenek 1 ve uygulanan parmak izi = bulutun verdiği → terminalleri **yeni opak ada** geçir (kanal
açılınca kutu elle kurulmuş sertifikadan yönetilen ada geçer) → üretim ACME dizini.

**Bilinen riskler / kontrol:**

- **DNS rebinding koruması:** bazı modem/DNS'ler özel adres döndüren genel kayıtları düşürür.
  Terminalden `nslookup <ad>` özel adresi döndürmüyorsa şubede yerel DNS kaydı ya da korumanın
  kutu bölgesi için istisnası gerekir.
- **Hız sınırı:** Let's Encrypt yenileme muafiyetine GÜVENİLMEZ; kalıcı başarısız talep kutuda
  6 saat bekletilir, bulutta 5 denemede (5/15/45/135 dk) kapanır.
- **Anahtar deposu:** kutu sertifikayı kalıcı anahtarla yükler; ECDSA için makine deposu
  LocalService'e kapalıysa kullanıcı deposuna düşülür (loopback el sıkışmasıyla doğrulandı).

**Görünüm:**

- Host filo görünümü: `GET api/host/devices/branch-box-certificates?onlyProblems=true` — en acil
  durum başta. Tek kutu: `GET api/host/devices/branch-box-certificates/{kutuId}`.
- Kiracı (terminal kurulumu için ad): `GET api/devices/branch-boxes/{kutuId}/certificate`.
- Kanal görünümü (REST-330): `CertificateRotation` kanalının hata kodu `Certificate:Expired` /
  `Certificate:ExpiringSoon` ya da döngünün kendi hatasıdır; elle kurulmuş sertifikası eskiyen kutu
  da burada düşer.

| Durum (`health`) | Anlamı | İlk bakılacak |
| --- | --- | --- |
| `Pending` | Talep otoritede ya da kutu 24 saat içinde etkinleştirecek | Bekle |
| `NotActivated` | Verildi, kutu 24 saattir başkasını sunuyor | Kutunun kanal hata kodu; kutu çevrimiçi mi |
| `ExpiringSoon` | Sunulan sertifika ≤ 14 gün | `requestStatus`, `errorCode`, `attempts` |
| `Failed` | Son talep kalıcı başarısız | `errorCode` (ör. `…:caa`, `…:rejectedIdentifier`) |
| `Expired` | Terminaller bağlanamıyor | Aşağıdaki kurtarma, hemen |

**Başarısız rotasyonda kurtarma (sırayla):**

1. **Bulut `errorCode`'u oku.** `Certificate:IssuerNotConfigured` → bulut yapılandırması eksik
   (Zone/ACME/Cloudflare). `…:rateLimited` → bekle; üretim dizinindeysen staging'e dönüp deneme.
   `…:caa` / `…:rejectedIdentifier` → kutu bölgesinin CAA kaydı Let's Encrypt'e izin veriyor mu,
   bölge adı doğru mu. `…:dns` → Cloudflare belirtecinin bölge yetkisi ve TXT kaydının oluşup silindiği.
2. **Kutu kanal hata kodunu oku.** `Certificate:HandshakeFailed` → anahtar deposu (kutu olay
   günlüğü); `Certificate:ChainInvalid` → kutunun kök deposunda ISRG Root X1 var mı;
   `Certificate:KeyMismatch` → bulut/otorite hatası, kutu yeni anahtarla kendiliğinden yeniden dener.
3. Kalıcı başarısız talep kutuda 6 saat sonra yeni anahtarla kendiliğinden yeniden açılır. Beklemeden
   denemek için kutuda `identity/lan-cert/pending/` silinir; sonraki tur (≤ 5 dk) yeni CSR gönderir.
4. **Süre dolduysa ve bulut yolu hemen düzelmiyorsa:** geçerli bir sertifikayı elle
   `BranchBox:CertificatePath`/`CertificateKeyPath`'e koy ve `identity/lan-cert/current/` ile
   `previous/`'u bir yedek klasörüne taşı; sağlayıcı bir sonraki el sıkışmada elle kurulmuş yola
   düşer (yeniden başlatma gerekmez). Terminal adı elle kurulmuş sertifikanın adıyla aynı olmalı.

**Geri dönüş:** `Devices.Certificates.Enabled=false` → kutu yenilemez, etkin sertifikayı sunmaya
devam eder. Elle dönüş: `identity/lan-cert/current/`'i silmek sağlayıcıyı `previous/`'a, o da yoksa
`BranchBox:CertificatePath`'e düşürür (servis yeniden başlatma gerekmez, bir sonraki el sıkışma).

**Doğrulama (2026-09-19, geliştirme makinesi):** Device 261, BranchBox 203, Sync 232, UpdateAgent 37
test geçti. ACME istemcisi imzayı/nonce'u/TXT değerini bağımsız doğrulayan sahte RFC 8555
sunucusuna, Cloudflare istemcisi sahte v4 API'sine karşı sınandı; kutu etkinleştirmesi gerçek
loopback TLS el sıkışmasıyla sınandı. **Yapılmadı:** Let's Encrypt staging + gerçek Cloudflare
bölgesiyle uçtan uca verme ve gerçek kutuda terminalden bağlantı — pilot öncesi zorunlu.
