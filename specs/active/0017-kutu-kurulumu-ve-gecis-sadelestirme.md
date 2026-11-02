# Spec 0017 — Kutu kurulumu ve geçiş sadeleşir: kurulum dosyası, tek düğmeli geçiş, tek yol

- Status: In progress
- Approved by / on: Talip, 2026-10-22 (K1–K3 analizde; S1–S2 sapmaları ve A1–A3 açıkları spec onayıyla)
- Mode: lite
- Plan: `specs/plans/0017-plan.md`
- Source: REST-359 (epic REST-338). K1–K3 kararları 22 Ekim 2026'da onaylandı.

## Intent

Platform ekibi bir şube kutusunu kurup şubeyi kutuya geçirmek için bugün yaklaşık 16 elle adım
atıyor ve 4 ayar bayrağını doğru konumda tutmak zorunda. Kurucu üç kimliği ve bulut adresini elle
yazıyor; host geçişte üç ayrı eylem yürütüyor ve şube bu sürenin tamamında satış yazamıyor;
kiracının yapması gereken hazırlık yalnız rehberde duruyor. Başarı şudur: host kutuyu ekleyip tek
bir kurulum dosyası indirir, kurucu hiçbir alan doldurmadan kurar, kiracı eksiklerini tek kartta
görür, host geçişi tek eylemle başlatır ve kutu hazır olduğunda kendiliğinden aktive olur.
Sistem canlıda olmadığı için eski davranışı koruyan bayraklar kaldırılır ve tek yol kalır. LAN
sertifikasının sahada kanıtlanması ve filo güncellemesinin araçları yenilememesi bu işin konusu
değildir.

## Terimler

- **Kurulum dosyası:** host'un bir kutu için bulut ekranından indirdiği dosya. Kutunun
  kiracısını, şubesini, kimliğini, bulut adresini ve — kutu `Pending` durumundaysa — enrollment
  token'ını taşır. Kurulum paketinin (`BranchBox-Installer-<sürüm>.zip`) parçası değildir; kurucu
  onu açılmış paketin klasörüne koyar.
- **Şube ayar dosyası:** kurulum paketindeki şablondan üretilen `branch-settings.json`. Bu işten
  sonra yalnız kurulum klasörü, LAN portu ve SQL bağlantı dizesini taşır ve isteğe bağlıdır.
- **Geçiş (cutover):** şubenin yazma otoritesinin buluttan kutuya devri (`docs/domain.md`).
- **Kiracı onayı:** şube müdürünün "bu şube bu kutuya geçebilir" kaydı. Süresi geçişi
  *başlatmak* için geçerlidir; başlamış bir geçişin aktivasyonunu süre engellemez (bugünkü kural,
  korunur).
- **Geçişi başlat:** host'un tek geçiş eylemi. Kutunun durumuna göre bir sonraki adımı yürütür.
- **Hazırlık kartı:** kiracı ve host ekranında geçişten önce neyin eksik olduğunu gösteren kart.
  Maddeleri **engel** (geçiş başlatılamaz) ya da **uyarı** (geçiş başlatılabilir) olarak işaretlenir.
- **Terminal adresi:** terminal tarayıcısının kutuya bağlanacağı tam adres
  (`https://<kutu adresi>:<LAN portu>/app`).

## Requirements

**K1 — Kurulum dosyası**

- R1. Host, `Revoked` dışındaki her durumdaki kutu için bulut ekranından kurulum dosyası indirir.
  Kutuya enrollment token'ı üretme izni olan host kullanıcısı indirebilir; izni olmayan
  indiremez.
- R2. Kutu `Pending` durumundaysa her indirme yeni bir enrollment token'ı üretir ve kutunun daha
  önce üretilmiş token'ını geçersiz kılar. Token ömrü bugünkü gibi 24 saattir.
- R3. Kutu `Pending` dışındaki bir durumdaysa kurulum dosyası token taşımaz; yeniden kurulum
  kutunun mevcut kimliğiyle çalışır.
- R4. Kurulum dosyasındaki bulut adresi kiracının doğrulanmış özel alan adıdır. Kiracının
  doğrulanmış özel alan adı yoksa kiracının platform alt alan adıdır.
- R5. Kurulum, açılmış paket klasöründe kurulum dosyasını bulursa kiracı, şube, kutu kimliğini ve
  bulut adresini oradan alır. Kurucu bu dört değeri hiçbir dosyaya yazmaz.
- R6. Şube ayar dosyası isteğe bağlıdır. Yoksa kurulum klasörü, LAN portu ve SQL bağlantı dizesi
  bugünkü şablon varsayılanlarıyla kullanılır.
- R7. Şube ayar dosyası kiracı, şube, kutu kimliği ya da bulut adresinden birini taşıyor ve değer
  kurulum dosyasındakinden farklıysa ön kontrol durur ve farkı alan adıyla listeler. Sisteme
  dokunulmaz.
- R8. Paket klasöründe kurulum dosyası yoksa ve şube ayar dosyası dört kimlik değerini taşımıyorsa
  ön kontrol durur ve kurulum dosyasının host ekranından indirilmesini söyler.
- R9. Kurulum dosyasındaki token kutuya bugünkü kuralla konur: kutunun kimliği ya da token'ı zaten
  varsa konmaz. Konan token'ın kaynağı paket klasöründen silinir.

**K2 — Tek düğmeli geçiş**

- R10. Host'un kutu ekranında geçiş için tek eylem vardır: **Geçişi başlat**. Ayrı "paketi
  hazırla" ve "aktive et" eylemleri kalkar. Geçişi iptal etme eylemi bugünkü gibi kalır.
- R11. Kutu `Enrolled` ya da `Failed` durumundayken Geçişi başlat başlangıç paketini hazırlar.
  Bugünkü önkoşullar değişmez: süresi dolmamış, iptal edilmemiş kiracı onayı ve hazırlık
  kartında engel olmaması.
- R12. Bulut kutunun aktarımını tam bulup kutuyu `Ready` yaptığında, kutunun pakete bağlı ve
  iptal edilmemiş bir kiracı onayı varsa aktivasyon kendiliğinden yapılır. Onayın süresi dolmuş
  olsa da aktivasyon yapılır.
- R13. Kendiliğinden aktivasyon başarısız olursa kutu `Ready` kalır, sebep kutu ekranında görünür
  ve Geçişi başlat `Ready` durumundaki kutuda aktivasyonu yeniden dener.
- R14. Kendiliğinden aktivasyon, kutunun yaşam döngüsü denetim kaydına "kendiliğinden" işaretiyle
  ve geçişi başlatan host kullanıcısıyla yazılır.

**K3 — Tek yol**

- R15. Her yeni kutu enrollment sonrasında `Enrolled` olur ve aktive olmak için geçişten geçer.
  Aktarımsız doğrudan aktivasyon yolu kalkar. Daha önce aktive olmuş kutular değişmez.
- R16. Satır eklenirken tüketimin dondurulması ve buluta taşınması her kiracıda her zaman
  çalışır; açıp kapatan iki ayar kalkar.
- R17. Kanal sağlığı görünümü her kiracıda her zaman açıktır; açıp kapatan ayar kalkar.
- R18. Kalkan dört ayar ayar ekranlarında görünmez. Veritabanında daha önce yazılmış değerleri
  davranışı etkilemez.

**Hazırlık kartı**

- R19. Hazırlık kartı bugünkü üç engele (açık sipariş, açık kasa oturumu, açık iş günü) ek olarak
  şunları gösterir:
  - Kutu `Enrolled`, `Failed` ya da `Ready` değil: **engel**.
  - Şubede satışa açık ürün sayısı 0: **engel**.
  - Şubede satışa açık ürünlerden, kutunun 1 adetlik satışında "yetersiz stok" diye
    reddedeceği ürün sayısı 1 ya da daha fazla: **uyarı**, sayıyla. Sayım kutunun satıştaki stok
    kuralıyla yapılır: reçeteli ve kombo ürünlerde hammadde ve bileşen stoğu, doğrudan stoğa bağlı
    üründe bağlı stok kartı (kart yoksa bakiye 0 sayılır) esas alınır; stok tüketmeyen ürün sayılmaz.
    Eksi stok ayarı açıkken bu madde gösterilmez.
- R20. Uyarı geçişi engellemez; engel varken Geçişi başlat çalışmaz ve engeli adıyla söyler.

**Kurulum kolaylıkları**

- R21. `INSTALL.cmd`, Windows'un internetten indirilen dosyalara koyduğu engeli paket klasöründeki
  dosyalardan kendisi kaldırır; kurucunun zip'e sağ tıklayıp engeli kaldırması gerekmez.
- R22. Kiracının ve host'un kutu ekranı terminal adresini metin ve QR kodu olarak gösterir.
  Kutunun yönetilen LAN sertifikası varsa adres o sertifikadaki addır; yoksa kutunun bildirdiği
  yerel ağ IPv4 adresidir. Kutu birden fazla yerel ağ adresi bildirmişse ekran hepsini metin
  olarak listeler; QR kodu listedeki ilk adresi taşır. QR kodu kurulum çıktısında değil, yalnız
  bu ekranlarda gösterilir: kutunun kendi ekranı olmayabilir ve terminalleri kuran kişi bulut
  ekranını kendi cihazından açar.
- R23. Bulut kutunun adresini bilmiyorsa ekran QR kodu göstermez ve kutunun buluta bağlanınca
  adresini bildireceğini yazar.
- R24. Kurulum sonunda `INSTALL.cmd` çıktısı terminal adresinin kutu ekranında QR koduyla
  bulunduğunu söyler.

**Belgeler**

- R25. `KUTU-REHBERI.md` §6.2, §6.5, §7.2–§7.6 ve kurulum paketindeki `README.txt` yeni akışa göre
  yazılır; kaldırılan ayarlar ve adımlar belgelerde geçmez.

## Constraints & out of scope

- Geçişin yetki ayrımı (ADR 2026-09-12) korunur: geçişi host yürütür, kiracı onayı kapıdır;
  kiracıya aktivasyon eylemi verilmez.
- Kurulum dosyası özel anahtar, kutu kalıcı sırrı ya da SQL parolası taşımaz.
- Ekran metinleri `tr/en/ru` üçlüsüyle eklenir.
- **Kanıt:** AC-8, AC-11 ve AC-37 temiz bir Windows VM'de kanıtlanır; bu adımları kullanıcı
  çalıştırır ve kanıtı (kurulum logu, bulut ekranındaki kutu durumu) geri getirir. Kalan kriterler
  otomatik testle kanıtlanır.
- Jira metninden iki onaylı sapma (22 Ekim 2026): kendiliğinden aktivasyonu onay süresinin dolması
  engellemez (R12); QR kodu kurulum çıktısında değil, bulut kutu ekranındadır (R22, R24).
- **Kapsam dışı:** LAN sertifikasının uçtan uca kanıtı; `Devices.Rollout.Enabled` ve
  `Devices.Certificates.Enabled` (Let's Encrypt + Cloudflare kanıtlanana kadar kapalı kalır);
  filo güncellemesinin `tools/` altındaki araçları yenilememesi; kısa eşleştirme koduyla kurulum;
  yeni donanıma taşıma (kimliği olan bir kutunun başka makinede yeniden kurulması).

## Acceptance criteria

**Kurulum dosyası**

- [ ] AC-1 — `Pending` kutu için host kurulum dosyasını indirir; dosya kiracı, şube, kutu kimliğini, bulut adresini ve geçerli bir token'ı taşır.
- [ ] AC-2 — Aynı `Pending` kutu için ikinci indirmeden sonra ilk dosyadaki token ile enrollment reddedilir.
- [ ] AC-3 — İkinci indirmenin token'ıyla enrollment başarılı olur.
- [ ] AC-4 — `Enrolled` kutu için indirilen dosya token taşımaz.
- [ ] AC-5 — `Revoked` kutu için indirme reddedilir.
- [ ] AC-6 — Token üretme izni olmayan host kullanıcısının indirmesi reddedilir.
- [ ] AC-7a — Doğrulanmış özel alan adı olan kiracıda dosyadaki bulut adresi o alan adıdır.
- [ ] AC-7b — Doğrulanmış özel alan adı olmayan kiracıda dosyadaki bulut adresi kiracının platform alt alan adıdır.
- [ ] AC-8 — Paket klasöründe yalnız kurulum dosyası varken (şube ayar dosyası yok) `INSTALL.cmd` temiz makinede kurulumu tamamlar ve kutu bulutta `Enrolled` olur.
- [ ] AC-9 — Şube ayar dosyasındaki kutu kimliği kurulum dosyasındakinden farklıyken ön kontrol durur, farkı alan adıyla yazar ve sisteme dokunmaz.
- [ ] AC-10 — Paket klasöründe kurulum dosyası yok ve şube ayar dosyası kimlik değerlerini taşımıyorken ön kontrol durur ve kurulum dosyasının indirilmesini söyler.
- [ ] AC-11 — Kimliği olan kutuda token taşıyan kurulum dosyasıyla yeniden kurulumda token kutuya konmaz ve kutunun kimliği değişmez.
- [ ] AC-12a — Kurulum dosyasında enrollment token'ı dışında sır (imza özel anahtarı, kutunun kalıcı sırrı, SQL parolası) bulunmaz.
- [ ] AC-12b — Kurulum logunda token değeri geçmez.

**Tek düğmeli geçiş**

- [ ] AC-13 — Host kutu ekranında "paketi hazırla" ve "aktive et" eylemleri yoktur; Geçişi başlat ve geçişi iptal etme vardır.
- [ ] AC-14 — `Enrolled` kutuda, süresi dolmamış kiracı onayı ve engelsiz hazırlık kartıyla Geçişi başlat paketi hazırlar.
- [ ] AC-15 — Kiracı onayı yokken Geçişi başlat reddedilir.
- [ ] AC-16 — Süresi dolmuş kiracı onayıyla Geçişi başlat reddedilir.
- [ ] AC-17 — Aktarım tam bulunduğunda kutu ek bir host eylemi olmadan `Active` olur ve şubenin geçiş kilidi kalkar.
- [ ] AC-18 — Kiracı onayının süresi aktarım sürerken dolsa da kutu `Ready` olunca kendiliğinden `Active` olur.
- [ ] AC-19 — Aktarım sürerken kiracı onayı iptal edilirse kutu `Ready` olduğunda aktive olmaz.
- [ ] AC-20 — Kendiliğinden aktivasyon başarısız olduğunda kutu `Ready` kalır ve sebep kutu ekranında görünür.
- [ ] AC-21 — `Ready` kutuda Geçişi başlat aktivasyonu yeniden dener ve başarılı olursa kutu `Active` olur.
- [ ] AC-22 — `Failed` kutuda Geçişi başlat yeni bir paket hazırlar.
- [ ] AC-23 — Kendiliğinden aktivasyon denetim kaydında "kendiliğinden" işaretiyle ve geçişi başlatan host kullanıcısıyla görünür.
- [ ] AC-24 — Aynı kutu için kendiliğinden aktivasyon ile host'un Geçişi başlat eylemi aynı anda çalıştığında kiracı onayı bir kez tüketilir ve kutu bir kez aktive olur.

**Tek yol**

- [ ] AC-25 — Yeni kutu enrollment sonrasında `Enrolled` olur, `Active` olmaz.
- [ ] AC-26 — Daha önce `Active` olan kutu bu değişiklikten sonra `Active` kalır.
- [ ] AC-27 — Ayar değeri yazılmamış bir kiracıda kutu satır eklerken tüketimi dondurur ve buluta taşır.
- [ ] AC-28 — Veritabanında tüketim dondurma ayarı "kapalı" yazılmış kiracıda da kutu tüketimi dondurur ve buluta taşır.
- [ ] AC-29 — Kanal sağlığı ayarı "kapalı" yazılmış kiracıda kanal sağlığı ekranda görünür.
- [ ] AC-30 — Kiracı ve host ayar ekranlarında kalkan dört ayar görünmez.

**Hazırlık kartı**

- [ ] AC-31 — Kutu `Pending` iken kart "kutu buluta kaydolmadı" engelini gösterir.
- [ ] AC-32 — Şubede satışa açık ürün yokken kart engel gösterir ve Geçişi başlat reddedilir.
- [ ] AC-33 — Eksi stok ayarı kapalıyken bağlı stok kartının bakiyesi 0 olan, doğrudan stoğa bağlı satışa açık ürün uyarı sayısına girer ve Geçişi başlat çalışır.
- [ ] AC-34 — Bağlı stok kartı olmayan, doğrudan stoğa bağlı satışa açık ürün uyarı sayısına girer.
- [ ] AC-34a — Bir hammaddesinin stoğu 1 adetlik satışa yetmeyen reçeteli ürün uyarı sayısına girer.
- [ ] AC-34b — Hammaddelerinin stoğu 1 adetlik satışa yeten reçeteli ürün uyarı sayısına girmez.
- [ ] AC-34c — Bir bileşeninin stoğu 1 adetlik satışa yetmeyen kombo ürün uyarı sayısına girer.
- [ ] AC-35 — Eksi stok ayarı açıkken stok uyarısı gösterilmez.
- [ ] AC-36 — Stok tüketmeyen ürün uyarı sayısına girmez.

**Kurulum kolaylıkları**

- [ ] AC-37 — Tarayıcıdan indirilip engel kaldırılmadan açılan paketle `INSTALL.cmd` "başka bir bilgisayardan geldi" engeline takılmadan kurulumu tamamlar.
- [ ] AC-38 — Yönetilen LAN sertifikası olan kutunun ekranında QR kodu sertifikadaki adı taşıyan terminal adresini verir.
- [ ] AC-39 — Yönetilen LAN sertifikası olmayan kutunun ekranında QR kodu kutunun bildirdiği LAN IP adresini taşıyan terminal adresini verir.
- [ ] AC-39a — İki yerel ağ adresi bildiren kutunun ekranında iki adres metin olarak listelenir ve QR kodu ilk adresi taşır.
- [ ] AC-40 — Adresini hiç bildirmemiş kutunun ekranında QR kodu yoktur ve açıklama metni vardır.
- [ ] AC-41 — Kiracı kullanıcısı yalnız erişebildiği şubenin kutusunun terminal adresini görür.
- [ ] AC-42 — `INSTALL.cmd` başarılı bitişte terminal adresinin kutu ekranında olduğunu yazar.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Learning pass done (`docs/conventions.md` "Öğrenme turu"): pitfall / ADR added, or "nothing new" stated
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | |
| Fix rounds | |
| Review findings: real / noise | |
| Regressions introduced | |
| Bugs escaped to production | |
