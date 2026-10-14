# Spec 0015 — Stok transferi kutulu şubelere iner, iptalde kaynak stoğunu kaynağın yazarı geri yükler

- Status: Shipped
  <!-- 2026-10-14'te Talip'in kararıyla kapatıldı. Üç inceleme turu: 1. turda 5, 2. turda 2 gerçek bulgu düzeltildi,
       3. tur temiz. VERIFY 34/34 kanıtlı; AC-34 VM gözlemi kabul edilerek B41'e bırakıldı. Triyajlar plan 0015 sonunda. -->
- Shipped: Talip, 2026-10-14 (REST-358)
- Approved by / on: Talip, 2026-10-14 (ön inceleme K1 durum yalnız ileri, kendi tarafı korunur · K2 kaynak kutu geri yükler, hareket buluta gider · K3 kanal açık ve yeni kapanmış transferleri taşır · K4 B35 kapsam dışı; spec onayında üç karar: S1 kapanıştan sonra 30 gün pencere, iptal zamanı kaydedilir · S2 30 günden uzun bağlantısız kutu yeniden kurulur · S3 AC-34 VM gözlemi, VM yoksa test host'unda iki kutulu şube)
- Mode: lite
- Plan: `specs/plans/0015-plan.md`
- Source: REST-358 (epic REST-347). Bekleyen bulgular B33 ve B34 (`docs/analysis/sync-bekleyen-bulgular.md`);
  spec 0013 karar K3 ile ayrıldı. Ön inceleme kararları K1–K4: Talip, 2026-10-14.

## Intent

Kutulu bir şubeye gönderilen transfer o şubenin kutusunda görünmeli; şube transferi kutudan teslim alabilmeli
ve iptal edebilmeli. Kaynak şubenin kutusu da transferin teslim alındığını ya da iptal edildiğini görmeli.
Bugün transfer kutuya yalnız başlangıç paketiyle iniyor: paketten sonra oluşan transfer hedef kutuda yok,
kaynak kutuda da transfer sonsuza dek gönderilmiş durumda kalıyor. İkinci sorun iptalde çıkıyor. Gönderilmiş
transfer iptal edilince kaynak şubenin stoğu geri yüklenmeli ve bu yüklemeyi kaynak şubenin yazarı yapmalı:
şubenin kutusu varsa kutu, yoksa bulut. Bugün bulut kutulu kaynağın stoğuna yazmaya çalışıyor; kutulu kaynak
için bulutun ve hedef kutunun iptalinde de geri yükleme mutabakata bırakılıyor. Başarı şudur: iki şube
arasındaki her transfer, şubelerin kutulu olup olmamasından bağımsız olarak iki tarafta aynı son duruma
ulaşır ve kaynak stoğu buluttaki ve kutudaki kartta aynı kalır. Taslak transferin iptalindeki stok hatası
(B35) bu işe girmez.

## Terimler

Spec 0013'teki terimler (envanter belgesi, stok kartı, parti, birim maliyet, satır anahtarı, kaynak şube,
hedef şube) ve spec 0009'daki terimler (olay, akış, projektör, mutabakat işareti) aynı anlamla kullanılır.
Ek olarak:

- **Kutulu şube:** yazma otoritesi kutuda olan şube. Geçiş kilidi süren şube kutulu sayılmaz.
- **Şubenin yazarı:** şubenin stok kartına ve kendi tarafının transfer bilgisine yazan taraf. Kutulu şubede
  kutu, diğer şubede buluttur.
- **Tanım kanalı:** buluttan kutuya düzenli aralıkla inen tanım verisi (malzeme, reçete, tedarikçi,
  gönderilmiş satınalma siparişi).
- **Kaynak tarafının bilgisi:** transferin satırları ve miktarları, gönderim zamanı ve gönderen, satırların
  gönderimdeki birim maliyeti ve kaynak partileri.
- **Hedef tarafının bilgisi:** teslim zamanı ve teslim alan, satırların teslim miktarı, iptal zamanı.
- **Durum sırası:** taslak → gönderildi → teslim alındı ya da iptal edildi. Teslim alındı ve iptal edildi
  son durumdur. Taslaktan iptal edildiye doğrudan geçilebilir.
- **Kapanış zamanı:** teslim alınan transferde teslim zamanı, iptal edilen transferde iptal zamanı.

## Requirements

### R1 — Transfer tanım kanalıyla kutuya iner

- R1a. Tanım kanalı, şubenin kaynağı ya da hedefi olduğu gönderilmiş transferlerin hepsini taşır.
- R1b. Tanım kanalı, şubenin kaynağı ya da hedefi olduğu ve kapanış zamanı son 30 gün içinde olan
  teslim alınmış ve iptal edilmiş transferleri taşır.
- R1c. Tanım kanalı taslak transfer taşımaz.
- R1d. Tanım kanalı, şubenin taraf olmadığı transferi taşımaz.
- R1e. Transfer iptal edildiğinde iptal zamanı kaydedilir. Kutuda iptal edilen transferin iptal zamanı kutunun
  değeridir ve buluta olayla gider.

### R2 — Kutu inen transferi durum sırasına göre uygular

- R2a. Kutuda olmayan transfer kutuya eklenir.
- R2b. Kutudaki transferin durumu inen transferin durumundan ilerideyse kutu kayda dokunmaz.
- R2c. Kutudaki transferin durumu inen transferin durumuyla aynıysa kutu kayda dokunmaz.
- R2d. İnen transferin durumu ilerideyse kutu durumu ve karşı tarafın bilgisini yazar.
- R2e. Kutu kendi tarafının bilgisini inen transferden almaz; kendi kaydındaki değer kalır.
- R2f. Kutunun tanım kanalından uyguladığı transfer buluta olay olarak geri gönderilmez.
- R2g. Tanım kanalında bulunmayan transfer kutudan silinmez ve değiştirilmez.

### R3 — Gönderilmiş transferin iptalinde kaynak stoğunu kaynağın yazarı geri yükler

- R3a. Kaynak kutuda gönderilmiş durumdaki transfer tanım kanalıyla iptal edildiye geçince kaynak kutu
  teslim alınmamış satırların gönderilen miktarını kaynağın stok kartına geri yükler.
- R3b. Geri yüklenen miktarın birim maliyeti satırın kaynak kutudaki gönderim birim maliyetidir.
- R3c. Kaynak kutunun geri yüklemesi, kaynakta iş günü kapalıyken de yazılır.
- R3d. Kaynak kutunun geri yüklemesi, kaynakta sayım sürerken de yazılır.
- R3e. Kaynak kutunun geri yüklediği her stok hareketi buluta olay olarak gider ve bulutta kaynağın stok
  kartına uygulanır.
- R3f. Kaynak kutuda taslak durumdaki transfer tanım kanalıyla iptal edildiye geçince stok hareketi yazılmaz.
- R3g. Aynı iptal kaynak kutuya ikinci kez inince kutu ikinci kez geri yükleme yapmaz.
- R3h. Kaynak kutusuz şubeyse geri yüklemeyi bulut yapar; bu davranış değişmez.

### R4 — Bulut kutulu şubenin stok kartına yazmaz

- R4a. Kutusuz hedef şube bulutta gönderilmiş transferi iptal eder ve kaynak kutulu şubeyse iptal kabul edilir.
- R4b. R4a'daki iptalde bulut kaynak şubenin stok kartına hareket yazmaz.
- R4c. Kutulu hedef şubenin iptali buluta geldiğinde ve kaynak kutulu şubeyse bulut kaynak şubenin stok
  kartına hareket yazmaz.
- R4c2. Kutusuz hedef şube bulutta taslak transferi iptal eder ve kaynak kutulu şubeyse iptal kabul edilir; bulut
  kaynak şubenin stok kartına hareket yazmaz.
- R4d. Kaynak şubede geçiş kilidi sürerken bulutta yapılan iptal reddedilir; bu davranış değişmez.

### R5 — Bulut bu durumlar için mutabakat işareti açmaz

- R5a. Kutulu hedef şubenin iptali buluta geldiğinde ve kaynak kutulu şubeyse bulut mutabakat işareti açmaz.
- R5b. Kaynak kutunun gönderimi buluta transfer iptal edildikten sonra gelirse bulut mutabakat işareti açmaz.
  Gönderimin stok hareketleri bulutta kaynağın stok kartına uygulanır; geri yükleme R3a ile kaynak kutudan gelir.

## Constraints & out of scope

- Sistem production'da değil. Bu işten önce iptal edilmiş transferlerin iptal zamanı yoktur; bunlar tanım
  kanalıyla inmez. Kutular yeni sürümle yeniden kurulur, eski transferler başlangıç paketiyle gelir.
- 30 günden uzun bağlantısız kalan kutu, o süre içinde kapanan transferi tanım kanalından almaz. Bu sınır kabul
  edilir; bu durumda kutu yeniden kurulur.
- Taslak transferin iptalinde kaynak stoğunun fazladan artması (B35) bu işe girmez; bekleyen listede kalır.
- Hedef kutu taslak transferi göremez ve iptal edemez. Taslak kaynağın çalışma belgesidir (karar K3).
- Bu işten önce açılmış mutabakat işaretleri kapatılmaz ve ele alınmaz.
- Mutabakat ekranı (REST-300 / FED-181) bu işe girmez.

## Acceptance criteria

Kanal içeriği (R1):
- [ ] AC-1 — Kutusuz kaynak şube bulutta hedefi kutulu şube olan bir transferi gönderir. Hedef şubenin kutusu
  bir sonraki tanım turunda transferi gönderilmiş durumda, satırları, miktarları ve gönderim birim
  maliyetleriyle gösterir.
- [ ] AC-2 — Hedef kutu AC-1'deki transferi teslim alır. Hedef şubenin stok kartı kutuda ve bulutta teslim
  miktarı kadar artar; transfer bulutta teslim alındı durumundadır.
- [ ] AC-3 — Kutusuz hedef şube bulutta gönderilmiş bir transferi teslim alır. Kaynak kutu bir sonraki tanım
  turunda transferi teslim alındı durumunda, satırların teslim miktarlarıyla gösterir.
- [ ] AC-4 — Kapanış zamanı 29 gün önce olan iptal edilmiş transfer tanım kanalında bulunur.
- [ ] AC-5 — Kapanış zamanı 31 gün önce olan iptal edilmiş transfer tanım kanalında bulunmaz.
- [ ] AC-6 — Kapanış zamanı 31 gün önce olan teslim alınmış transfer tanım kanalında bulunmaz.
- [ ] AC-7 — 60 gün önce oluşturulmuş ve hâlâ gönderilmiş durumdaki transfer tanım kanalında bulunur.
- [ ] AC-8 — Taslak transfer tanım kanalında bulunmaz.
- [ ] AC-9 — Şubenin kaynak ya da hedef olmadığı transfer o şubenin tanım kanalında bulunmaz (şube izolasyonu).
- [ ] AC-10 — Başka kiracının transferi tanım kanalında bulunmaz (kiracı izolasyonu).
- [ ] AC-11a — Bulutta iptal edilen transferin iptal zamanı kaydedilir.
- [ ] AC-11b — Kutuda iptal edilen transferin iptal zamanı bulutta kutunun değeriyle kaydedilir.

Kutuda uygulama (R2):
- [ ] AC-12 — Kutuda teslim alınmış, buluta henüz ulaşmamış transfer tanım kanalıyla gönderilmiş durumda iner.
  Kutuda transfer teslim alındı durumunda ve teslim miktarlarıyla kalır.
- [ ] AC-13 — Kutuda gönderilmiş, bulutta taslak görünen transfer tanım kanalıyla inmez; kutudaki transfer
  değişmez. (Kanal taslak taşımaz; kural AC-8 ile birlikte sınanır.)
- [ ] AC-14 — Kutuda gönderilmiş, bulutta taslaktan iptal edilmiş transfer kaynak kutuya iner. Kaynak kutuda
  transfer iptal edildi durumuna geçer; satırların gönderim birim maliyeti ve kaynak partileri kutudaki
  değerleriyle kalır.
- [ ] AC-15 — Aynı durumdaki transfer ikinci kez inince kutudaki kayıt değişmez.
- [ ] AC-16a — Kutunun tanım kanalından eklediği transfer için kutuda olay yazılmaz.
- [ ] AC-16b — Kutunun tanım kanalından güncellediği transfer için kutuda olay yazılmaz.
- [ ] AC-16c — Kapanış zamanı 30 günü aşıp tanım kanalından düşen transfer kutuda değişmeden kalır.

Kaynak kutuda geri yükleme (R3):
- [ ] AC-17 — Kutulu kaynağın gönderdiği transferi kutusuz hedef şube bulutta iptal eder. Kaynak kutu bir sonraki
  tanım turunda gönderilen miktarı kaynağın stok kartına geri yükler.
- [ ] AC-18 — AC-17'deki geri yüklemenin birim maliyeti satırın gönderim birim maliyetidir; stok kartının birim
  maliyeti kutuda ve bulutta aynıdır.
- [ ] AC-19 — AC-17'deki geri yükleme stok hareketi olarak buluta gider; kaynağın stok kartının bakiyesi kutuda
  ve bulutta aynıdır.
- [ ] AC-20 — Kutulu kaynağın gönderdiği transferi kutulu hedef iptal eder. Kaynak kutu bir sonraki tanım turunda
  stoğu geri yükler; kaynağın stok kartının bakiyesi kutuda ve bulutta aynıdır.
- [ ] AC-21 — Kaynak kutuda iş günü kapalıyken AC-17'deki geri yükleme yazılır.
- [ ] AC-22 — Kaynak kutuda sayım sürerken AC-17'deki geri yükleme yazılır.
- [ ] AC-23 — Aynı iptal kaynak kutuya ikinci kez inince ikinci bir stok hareketi yazılmaz.
- [ ] AC-24 — Kaynak kutuda taslak olan transfer iptal edilmiş olarak inince kutuda stok hareketi yazılmaz.
- [ ] AC-25 — Kaynak kutu bağlantısızken transferi gönderir; bu sırada kutusuz hedef şube transferi bulutta
  taslakken iptal eder. Bağlantı gelince kaynağın stok kartı kutuda ve bulutta gönderim öncesi bakiyeye döner.

Bulut tarafı (R3h, R4, R5):
- [ ] AC-26 — Kaynak kutusuz şubeyse bulutta yapılan iptal kaynağın stoğunu bulutta geri yükler (değişmeyen davranış).
- [ ] AC-27 — Kutulu hedefin iptali buluta geldiğinde ve kaynak kutusuz şubeyse bulut kaynağın stoğunu geri yükler
  (değişmeyen davranış).
- [ ] AC-28 — Kaynak kutulu şubeyken kutusuz hedef şubenin bulutta yaptığı iptal başarılı olur.
- [ ] AC-29 — AC-28'deki iptalde bulut kaynak şubenin stok kartına hareket yazmaz.
- [ ] AC-29b — Kaynak kutulu şubeyken kutusuz hedef şube bulutta taslak transferi iptal eder; iptal başarılı
  olur ve bulut kaynak şubenin stok kartına hareket yazmaz.
- [ ] AC-30 — Kutulu hedefin iptali buluta geldiğinde ve kaynak kutulu şubeyse bulut kaynak şubenin stok kartına
  hareket yazmaz.
- [ ] AC-31 — AC-30'daki durumda bulut mutabakat işareti açmaz.
- [ ] AC-32 — Kaynak kutunun gönderimi buluta transfer iptal edildikten sonra gelince bulut mutabakat işareti açmaz.
- [ ] AC-33 — Kaynak şubede geçiş kilidi sürerken bulutta yapılan iptal reddedilir ve transfer gönderilmiş
  durumda kalır.

Uçtan uca:
- [ ] AC-34 — İki kutulu şube arasında transfer oluşturulur, gönderilir ve teslim alınır. Transfer iki kutuda ve
  bulutta teslim alındı durumundadır; iki şubenin stok kartı kutularda ve bulutta aynıdır. Kanıt VM ortamında
  gözlemle verilir; VM kullanılamıyorsa Sync test host'unda iki kutulu şubeyle sınanır.
  <!-- 2026-10-14, Talip: VM gözlemi yapılmadı; kriter test host'undaki testle kapatılır, gözlem B41 olarak bekliyor. -->


## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation) — AC-34 VM gözlemi B41
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale
- [x] Docs / ADRs updated if behavior or architecture changed (`modules/restaurant.sync/SYNC-EVENTS.md`
      transfer bölümü; B33 ve B34 kapatılır)
- [x] Learning pass done (`docs/conventions.md` "Öğrenme turu"): pitfall / ADR added, or "nothing new" stated
      — yeni pitfall yok; öğrenilenler oturum hafızasına yazıldı
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 2 (öz-eleştiri: taslak iptali ve kanaldan düşen transfer; AC-34 kapanış notu) |
| Fix rounds | 2 |
| Review findings: real / noise | 7 / 0 |
| Regressions introduced | 0 |
| Bugs escaped to production | 0 (production yok) |
