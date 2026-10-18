# Spec 0016 — Başlangıç aktarımında satış geçmişi partiler hâlinde uygulanır

- Status: In progress
- Approved by / on: Talip, 2026-10-18 (D1–D4 soru turunda, D5–D8 spec onayıyla)
- Mode: lite
- Plan: `specs/plans/0016-plan.md`
- Source: REST-323 (epic REST-311 · ilgili: REST-320 ölçümü, FED-182 kurulum ekranı). Analiz
  anında Jira durumu: Postponed.
- Ölçüm raporu (önceki durum): `modules/restaurant.sync/BOOTSTRAP-VOLUME.md`

## Intent

Bir şube kutuya geçerken bulut bir başlangıç paketi hazırlar. Kutu bu paketi uygulayıp aktive
olana kadar şube satış yazamaz. REST-320 ölçümü, tipik bir şubede (12 ay, ~150 sipariş/gün) bu
uygulamanın 39 dakikada bitmediğini gösterdi. Aynı ölçümde kutu 1,2 GB belleğe çıktı, kesintide
39 dakikalık işin tamamı geri alındı ve kurulum ekranı bu süre boyunca ilerleme gösteremedi.
Platform ekibi bir yıllık satış geçmişinin kutuya aktarılmasını ve geçişin şubeye kaç dakikaya mal
olduğunun ölçülüp bilinmesini istiyor. Başarı şudur: aktarım iki hacim profilinde de biter,
kesintiden sonra kaldığı yerden devam eder, bellek sipariş sayısıyla büyümez ve ilerleme aktarım
boyunca görünür. Bu iş geçmişin aktivasyondan **önce** aktarılması kararını korur. Geçmişi
aktivasyondan sonra arka planda aktarmak bu işin konusu değildir.

## Terimler

- **Başlangıç paketi:** bulutun bir şube için hazırladığı, bölümlerden oluşan veri paketi. Kutu
  onu aktivasyondan önce uygular.
- **Bölüm:** paketin adlandırılmış bir parçası. Örnek: `Orders` bölümü siparişleri, sipariş
  satırlarını, seçili modifiyeleri, ödemeleri ve sahiplik geçmişini taşır. Bölümün kayıt sayısı
  paketin manifestinde yazılıdır.
- **Kök kayıt:** bölümün ana kaydı. `Orders` bölümünde kök kayıt siparişin kendisidir. Bölümdeki
  diğer kayıtlar bir köke bağlıdır (**bağlı kayıt**).
- **Parti:** bir bölümden belirli sayıda kök kayıt ve bu köklerin bütün bağlı kayıtları. Bir
  partinin kayıtları birlikte yazılır ve birlikte kalıcı olur. Parti, bugünkü kodda geçen "atomik
  grup" (bölümleri yabancı anahtar bağımlılığına göre toplayan grup) ile aynı şey değildir.
- **Parti boyutu:** bir partideki kök kayıt sayısı. Son parti daha küçük olabilir.
- **Koşu:** kutunun bir paketi uygulama denemesi. Paket başına tek koşu vardır. Kesintiden sonra
  aynı koşu devam eder.
- **Cutover kilidi:** paket hazırlanırken konan ve aktivasyonda kalkan kilit. Kilit süresince şube
  satış yazamaz (`docs/domain.md` → Cutover).
- **Durum bilgisi:** kutunun kurulum ekranına verdiği aktarım ilerlemesi (koşunun durumu, uygulanan
  bölüm ve kayıt sayısı).
- **Tipik profil:** 12 ay, ~150 sipariş/gün (REST-320 ölçümünde 55.223 sipariş).
- **Yüksek hacim profili:** 12 ay, ~600 sipariş/gün (~220 bin sipariş).

## Requirements

**Partili uygulama**

- R1. Kutu başlangıç paketinin her bölümünü partiler hâlinde uygular. Kök kayıt sayısı parti
  boyutunu aşmayan bölüm tek partide uygulanır.
- R2. Her parti kendi başına kalıcı olur. Bir parti yazıldıktan sonra kutu dursa da o partinin
  kayıtları kutuda kalır.
- R3. Bir kök kayıt ve onun bütün bağlı kayıtları aynı partide yazılır. Bir siparişin satırı,
  seçili modifiyesi, ödemesi ya da sahiplik geçmişi başka bir partiye düşmez.
- R4. Parti boyutu kutunun yerel yapılandırmasından okunur. Varsayılan değer 2.000'dir.
  - Ayar hiç tanımlı değilse kutu 2.000 kullanır ve uyarı yazmaz.
  - Ayar tanımlı ama değeri boş, sayı olmayan, 0 ya da negatifse kutu 2.000 kullanır ve kutu
    günlüğüne bir uyarı yazar. Aktarım durmaz.

**Kesintiden devam**

- R5. Kutu her partiden sonra bölüm içindeki ilerlemeyi kalıcı olarak kaydeder. Kesintiden sonra
  koşu bölümü baştan almaz: kalıcı olmuş son partiden sonraki partiden devam eder. Kesinti kutu
  sürecinin durması ya da bulut bağlantısının kopması olabilir.
- R6. Kesinti bir partinin yazımı sırasında olduysa o parti devamda yeniden yazılır ve duplicate
  kayıt üretmez.

**Kayıt sayısı doğrulaması**

- R7. Kayıt sayısı doğrulaması bölüm sonunda, bölümün bütün partilerinin toplamıyla yapılır.
  Kesintiden önce kalıcı olmuş partiler bu toplama dahildir.
- R8. Toplam manifestteki sayıyla tutmazsa koşu bugünkü kayıt sayısı uyuşmazlığı hata koduyla
  başarısız olur ve kutu Ready durumuna geçmez. Kalıcı olmuş partiler silinmez. Düzeltme yeni bir
  paketle yapılır: yeni paket aynı kayıtların üzerine yazar, duplicate üretmez.

**İlerlemenin görünmesi**

- R9. Aktarım sürerken kutunun durum bilgisi cevap verir. Uygulanan kayıt sayısı her partiden
  sonra artar.
- R10. Aktarım sürerken kutu buluta heartbeat göndermeye devam eder. Buluttaki aktarım ilerlemesi
  kutudaki ilerlemeyle birlikte artar.

**Bellek**

- R11. Aktarım boyunca kutu sürecinin tepe bellek kullanımı sipariş sayısından bağımsızdır ve
  parti boyutuyla sınırlıdır. Sınır kutu sürecinin tamamını kapsar: indirilen paket içeriğinin
  bellekte tutulması da bu sınırın içindedir. Bu gereği karşılamak için bulutun paketi hazırlama
  biçimi değişebilir.

**Korunan davranışlar**

- R12. Tamamlanmış bir paketin ikinci uygulaması duplicate kayıt ya da yan etki üretmez.
- R13. Aktarılan geçmiş sipariş fiş bastırmaz, stok tüketmez ve buluta olay göndermez.
- R14. Paketteki her kaydın kiracısı ve şubesi kutunun kiracısı ve şubesiyle karşılaştırılır.
  Kapsam dışı kayıt kutuya yazılmaz ve koşu kapsam hatasıyla başarısız olur. Daha önce kalıcı
  olmuş partilerin kayıtları (kendileri kapsam içinde doğrulanmıştır) kutuda kalır.
- R15. Hiçbir parti, içeriği bulutun bildirdiği özetle doğrulanmadan yazılmaz.
- R16. Aktarılan kayıtların kimlik değerleri korunur. Aktarımdan sonra kutuda açılan yeni
  siparişin satırı, aktarılan satırlarla kimlik çakışması üretmez.
- R17. Kutuya sürekli inen tanım değişikliklerinin (katalog, reçete, tanımlar) uygulanma
  davranışı değişmez.

**Ölçüm**

- R18. Aktarım iki profilde gerçek SQL Server'da uçtan uca koşulur. Sonuç, REST-320 ölçüm
  raporundaki tablolarla karşılaştırılabilir biçimde yazılır: paket hazırlama süresi, indirme ve
  uygulama süresi, cutover kilidinin toplam süresi, tepe ve sürekli bellek, CPU süresi, kutu
  veritabanının büyümesi. Rapor her profil için cutover kilidi süresini 30 dakika hedefiyle
  karşılaştırır.

## Constraints & out of scope

**Kısıtlar**

- Cutover kilidinin davranışı değişmez: kilit paket hazırlanırken konur, aktivasyonda kalkar.
  Geçmiş aktivasyondan önce aktarılır (REST-319 kararı K6 korunur).
- Ölçümler kopya veritabanlarında yapılır. Geliştirme veritabanlarına dokunulmaz. Hacim verisi
  `etc/volume-seed/seed-branch-volume.sql` ile üretilir (REST-320 ölçüm düzeni).
- Sistem üretimde değil, müşteri yok. Bu değişiklikten önce hazırlanmış paketlerle ve yarıda
  kalmış eski koşularla uyum gerekmez. Bulut ve kutu aynı sürümle dağıtılır.
- Değişiklikten önce okunacak tuzak bölümü: `docs/pitfalls.md` → "Şube kutusu: çalışma zamanı,
  kurulum ve betikler".

**Risk alanları**

| Alan | Dokunuyor mu | Neden |
|---|---|---|
| Kiracı/şube izolasyonu | Evet | Kayıt kapsam doğrulaması tek bölüm yazımından parti yazımına taşınıyor (R14). Kapsam deliği P0'dır. |
| Senkron/replikasyon | Evet | Başlangıç aktarımının uygulama birimi değişiyor. Bulutun paket biçimi de değişebilir (R11). Sürekli tanım kanalı korunmalı (R17). |
| EF migration | Büyük olasılıkla | Bölüm içi ilerlemenin kalıcı tutulması (R5) yeni bir alan gerektirebilir. Kararı plan verir. |
| Auth/CSRF | Hayır | Yeni bir uç ya da yetki eklenmiyor. |
| Kutunun çevrimdışı çalışması | Dolaylı | Aktarım aktivasyondan önce yapılır, satış davranışı değişmez. Değişen şey şubenin satış yazamadığı sürenin uzunluğu ve bulut bağlantısı koparsa devam (R5). |

**Kapsam dışı**

- Satış geçmişini aktivasyondan sonra arka planda aktarmak (REST-319 K6'nın yeniden ele alınması).
  Ölçüm 30 dakikayı aşarsa bu karar ayrı bir iş olarak açılır.
- 30 dakika bir kabul kapısı değildir. Süre ölçülür ve raporlanır.
- Kurulum ekranı ve ekranda yüzde ya da kalan süre gösterimi (FED-182).
- Kayıt sayısı tutmadığında kalıcı partilerin silinmesi.
- Pilot donanım için mutlak bir bellek sınırı. Tepe bellek raporlanır, kabul ölçütü profiller
  arasındaki orandır (AC-30).
- Gerçek şube ağı üzerinden indirme süresinin ölçümü.
- Bir yıllık geçmişin kutuda sorgulanma performansı (salt okunur geçmiş ekranları).
- Geçmiş penceresinin (12 ay) değiştirilmesi.

## Kararlar

Kullanıcı 2026-10-18'de onayladı:

- D1. Bellek sınırı kutu sürecinin tamamını kapsar, indirilen paket içeriği de dahil (R11).
  Gerekçe: pilot donanımdaki sorun 1,2 GB tepe bellek. Yalnız yazma tarafı sınırlansaydı yüksek
  hacimde açılmış paket içeriği yine yüzlerce MB tutardı.
- D2. 30 dakika hedefi raporlanır, kabul kapısı değildir. Gerekçe: Jira yalnız "süre raporlanır"
  diyor. Hedef aşılırsa geçmişi aktivasyondan sonra aktarmak ayrı bir karar işidir.
- D3. Kayıt sayısı tutmazsa kalıcı partiler kalır, koşu başarısız olur, kutu Ready olmaz (R8).
  Gerekçe: yeni paket aynı kayıtların üzerine duplicate üretmeden yazar. Silme ise geçmiş veriyi
  silen ayrı ve riskli bir yol açardı.
- D4. Geçersiz parti boyutu ayarında kutu varsayılan değeri kullanır ve uyarı yazar (R4).
  Gerekçe: bir yapılandırma hatası şubenin geçişini durdurmamalı.

Analistin öz-eleştiri turunda önerip spec'e işlediği kararlar (spec onayıyla birlikte onaylanır):

- D5. Ayar hiç tanımlı değilse uyarı yazılmaz. Uyarı yalnız tanımlı ama geçersiz değerde yazılır.
  Gerekçe: ayarın tanımlı olmaması normal kurulumdur. Her kurulumda uyarı yazmak uyarıyı anlamsız
  kılar.
- D6. Kapsam dışı kayıt bölümün ortasındaki bir partide çıkarsa önceki partiler kalır (R14).
  Gerekçe: önceki partilerin her kaydı kapsam içinde doğrulanmıştır, sızıntı yoktur. Tüm bölümü
  yazmadan önce taramak, bellek sınırı (D1) altında içeriği iki kez okumak demektir.
- D7. Eski paket ve yarım koşu uyumu gerekmez. Gerekçe: sistem üretimde değil.
- D8. Sayısal eşikler: durum bilgisi en fazla 2 saniyede cevap verir (AC-25). Yüksek hacim
  profilinin tepe belleği tipik profilin en fazla 1,25 katıdır (AC-30). Gerekçe: Jira sayı
  vermiyor. 1,25 kat, ~4 kat sipariş artışında belleğin büyümediğini ölçüm gürültüsü payıyla
  ayırt eder. 2 saniye, kurulum ekranının bekleme hissi vermeyeceği bir üst sınırdır.

**Açık soru yok.**

## Acceptance criteria

**Ölçüm (gerçek SQL Server, kopya veritabanları)**

- [ ] AC-1 — Tipik profilde koşu kesintisiz olarak Completed durumuna ulaşır.
- [ ] AC-2 — Yüksek hacim profilinde koşu kesintisiz olarak Completed durumuna ulaşır.
- [ ] AC-3 — Ölçüm raporu iki profil için R18'deki bütün ölçüleri yazar.
- [ ] AC-4 — Ölçüm raporu her profil için cutover kilidi toplam süresini (paket hazırlamanın
  başlangıcından aktivasyona) ve 30 dakika hedefiyle karşılaştırmasını yazar.

**Partili uygulama**

- [ ] AC-5 — Kök kayıt sayısı parti boyutunun 2,5 katı olan bölüm 3 partide uygulanır.
- [ ] AC-6 — Kök kayıt sayısı parti boyutuna eşit olan bölüm 1 partide uygulanır.
- [ ] AC-7 — Kök kayıt sayısı parti boyutundan 1 fazla olan bölüm 2 partide uygulanır.
- [ ] AC-8 — Kayıt içermeyen bölüm hata vermeden uygulanmış sayılır ve uygulanan kayıt sayısı
  0 olur.
- [ ] AC-9 — Her partiden sonra kutudaki her siparişin paketteki bütün bağlı kayıtları kutudadır.
- [ ] AC-10 — Her partiden sonra kutuda, siparişi kutuda olmayan bağlı kayıt yoktur.

**Parti boyutu ayarı**

- [ ] AC-11 — Ayar tanımlı değilse partiler 2.000 kök kayıtla yazılır ve günlükte parti boyutu
  uyarısı yoktur.
- [ ] AC-12 — Ayar 500 ise partiler 500 kök kayıtla yazılır.
- [ ] AC-13 — Ayar 0 ise partiler 2.000 kök kayıtla yazılır ve günlükte uyarı vardır.
- [ ] AC-14 — Ayar negatifse partiler 2.000 kök kayıtla yazılır ve günlükte uyarı vardır.
- [ ] AC-15 — Ayar boş ya da sayı olmayan bir değerse partiler 2.000 kök kayıtla yazılır ve
  günlükte uyarı vardır.

**Kesintiden devam**

- [ ] AC-16 — `Orders` bölümünde en az bir parti kalıcı olduktan sonra kutu süreci öldürülüp
  yeniden başlatılırsa, öldürmeden önce kalıcı olmuş partilerin kayıtları kutuda kalır.
- [ ] AC-17 — Aynı senaryoda koşu, kalıcı olmuş partileri yeniden yazmadan sonraki partiden devam
  eder.
- [ ] AC-18 — `Orders` bölümünün ortasında bulut bağlantısı kopup geri gelirse koşu kalıcı olmuş
  son partiden sonraki partiden devam eder.
- [ ] AC-19 — Kesinti bir partinin yazımı sırasında olursa o parti devamda yeniden yazılır ve
  kutuda duplicate kayıt oluşmaz.
- [ ] AC-20 — Kesintili bir koşu Completed olduğunda kutudaki her tablonun kayıt sayısı aynı
  paketin kesintisiz koşusundakiyle aynıdır. Bu senaryo tipik profilde gerçek SQL Server'da en az
  bir kez koşulur.

**Kayıt sayısı doğrulaması**

- [ ] AC-21 — Kesintili koşuda bölüm toplamı, kesintiden önce kalıcı olmuş partileri de sayar:
  doğru bir paket kayıt sayısı hatası vermeden Completed olur.
- [ ] AC-22 — Bölüm toplamı manifestten farklıysa koşu kayıt sayısı uyuşmazlığı hata koduyla
  Failed olur.
- [ ] AC-23 — Aynı durumda kutu Ready durumuna geçmez.
- [ ] AC-24 — Aynı durumda kalıcı olmuş partilerin kayıtları kutuda kalır.

**İlerlemenin görünmesi**

- [ ] AC-25 — Tipik profil aktarımı boyunca durum bilgisine 10 saniyede bir yapılan her istek
  2 saniye içinde cevap alır.
- [ ] AC-26 — `Orders` bölümü uygulanırken durum bilgisindeki uygulanan kayıt sayısı her partiden
  sonra artar.
- [ ] AC-27 — Aktarım boyunca bulutun kutudan aldığı ardışık iki heartbeat arasındaki süre, kutunun
  ayarlı heartbeat aralığının 2 katını aşmaz.
- [ ] AC-28 — `Orders` bölümü bitmeden bulutun kutu için gösterdiği uygulanan kayıt sayısı en az
  bir kez artar.

**Bellek**

- [ ] AC-29 — İki profil için kutu sürecinin aktarım boyunca tepe ve sürekli bellek kullanımı
  ölçülüp raporda yazılır.
- [ ] AC-30 — Yüksek hacim profilinin tepe bellek kullanımı, tipik profilin tepe bellek
  kullanımının 1,25 katını aşmaz.

**Korunan davranışlar**

- [ ] AC-31 — Completed durumdaki bir paketin ikinci uygulaması kutuya yeni kayıt yazmaz.
- [ ] AC-32a — Aktarılan geçmiş sipariş fiş bastırmaz.
- [ ] AC-32b — Aktarılan geçmiş sipariş stok tüketmez.
- [ ] AC-32c — Aktarılan geçmiş sipariş buluta gidecek olay üretmez.
- [ ] AC-33a — Kiracısı kutunun kiracısından farklı bir kayıt içeren parti yazılmaz ve koşu kapsam
  hatasıyla Failed olur.
- [ ] AC-33b — Şubesi kutunun şubesinden farklı bir kayıt içeren parti yazılmaz ve koşu kapsam
  hatasıyla Failed olur.
- [ ] AC-34 — İçeriği bildirilen özetle tutmayan bölümden hiçbir parti yazılmaz.
- [ ] AC-35 — Aktarım gerçek SQL Server'da tamamlandıktan sonra kutuda açılan yeni siparişin
  satırı kimlik çakışması olmadan kaydedilir.
- [ ] AC-36 — Kutuya sürekli inen tanım değişikliklerinin mevcut testleri değiştirilmeden geçer.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale
- [ ] Docs / ADRs updated if behavior or architecture changed (ölçüm raporu
  `modules/restaurant.sync/BOOTSTRAP-VOLUME.md` yeni sonuçlarla güncellenir)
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
