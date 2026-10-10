# Spec 0011 — Sipariş, ödeme ve satış tüketimi yalnız yeni yukarı kanaldan akar

- Status: Shipped
  <!-- 2026-10-10'da Talip'in kararıyla kapatıldı. İki inceleme turu yapıldı; gerçek bulgular düzeltildi
       (8fb63b2..d9083ce), triyaj plan 0011 sonunda. VERIFY'da 31 kriter kanıtlı; açıklar kabul edilerek
       kapatıldı ve docs/analysis/sync-bekleyen-bulgular.md B27–B30'a yazıldı: AC-33 VM gözlemi ile AC-13,
       AC-14, AC-15 ve AC-16..19'un SQL Server tarafı kanıtsız; AC-30b testi kriteri sınamıyor; T3'te
       Shared.Tests kararsız kırmızı. -->
- Approved by / on: Talip, 2026-10-10 (altı karar: K1 geçiş süresince komut ve olaylar şube başına tek gönderim sırasıyla gider · K2 bulut malzeme bakiyesini kutudan gelen stok hareketlerinden uygular · K3 kapanmış siparişin kendi şubesinden gelen olayı uygulanır · K4 tüketim planı kutuda kalır · K5 yeni yolun açma kapama ayarı kaldırılır · K6 eski biçimli sipariş komutu kalıcı ret alır; öz-eleştiriden üç düzeltme: bulut sahipliğindeki sipariş korunan davranış · sıra kaynaklı bekleme kanal sağlığında ayrı gösterilmez · birim maliyet kriteri korunur). Revizyon 1 — Talip, 2026-10-10, plan onayıyla (R-10): yeni yola geçmiş stok hareketinin tanımı "eski yoldan giden bir komutun içinde yazılmamış" oldu (satış sırasındaki son kullanma firesi; R1c, R1d, AC-6, AC-6a) · kutu saati korunan davranış (R1g, AC-1b)
- Mode: lite
- Plan: `specs/plans/0011-plan.md`
- Source: REST-353 (epic REST-347, faz F5; Jira metni 2026-10-10'da yeniden yazıldı; karar:
  `docs/decisions/0012-senkron-olgu-outbox-toleransli-okuma.md`). REST-356'nın sipariş kısmı bu işe alındı.

## Intent

Şube kutusunun sattığı sipariş, aldığı ödeme ve satıştan düşen stok buluta yalnız "son durum"
olarak gitmeli. Bulut bunları yeniden hesaplamadan kendi tablolarına yazmalı. Böylece kesinti
sırasında bulutta fiyat, KDV, kampanya ya da menü değişse bile şubenin satışı reddedilmez ve
kuyruğu durmaz. Sistem henüz production'da değil, etkilenecek şube ya da müşteri yok. Bu yüzden
gölge mod, pilot izleme ve şube şube geçiş yapılmaz: sipariş doğrudan yeni yola geçer ve siparişin
eski yolu silinir. Başarı: kutuda yapılan bir satış bulutta alan alan aynı görünür ve malzeme
bakiyesi kutudakiyle aynı olur. Kasa oturumu, iş günü ve envanter belgeleri bu işte yeni yola
geçmez (REST-354, REST-355); bunlar eski yolda kalırken siparişe olan bağımlılıkları bozulmaz.

## Terimler

Spec 0008 ve 0009'daki terimler (olay, gövde, zarf, akış, olay yakalama, olay outbox'ı, gönderici,
projektör, mutabakat işareti, eşitlik testi) aynı anlamla kullanılır. Ek olarak:

- **Eski yol:** kutunun işlemi komut olarak kaydedip buluta gönderdiği, bulutun komutu kendi iş
  kurallarıyla yeniden çalıştırdığı yol (replay).
- **Yeni yol:** kutunun aggregate'in son durumunu olay olarak gönderdiği, bulutun olayı yeniden
  hesaplamadan yazdığı yol.
- **Yeni yola geçmiş tip:** bu işten sonra yalnız yeni yoldan akan aggregate tipi: sipariş
  (satırları ve satır seçenekleriyle), ödeme ve yeni yoldan akan stok hareketi.
- **Yeni yoldan akan stok hareketi:** eski yoldan giden bir komutun (kasa, iş günü, envanter
  belgeleri, elle stok hareketi) içinde yazılmamış stok hareketi. Bunlar sipariş işlemlerinin
  yarattığı hareketlerdir: satış tüketimi, satır iptalinde tüketimin geri alınması, aynı iptalin
  fire kaydı ve satış tüketiminden önce son kullanma tarihi geçmiş partinin firesi. Eski yoldan
  giden bir komutun içinde yazılan stok hareketi (elle düzeltme, elle fire, transfer, üretim, mal
  kabul, tedarikçi iadesi, sayım farkı ve bu işlemlerin içindeki son kullanma firesi) bu tanıma
  girmez; bulutta komutun yeniden çalıştırılmasıyla oluşur.
- **Malzeme bakiyesi:** bir şubedeki malzemenin eldeki miktarı, birim maliyeti ve parti miktarları.
- **Gönderim sırası:** kutunun bir şube için ürettiği komut ve olayların yazıldığı sıra.

## Requirements

### R1 — Yeni yola geçmiş tipler yalnız yeni yoldan akar

- R1a. Kutu, sipariş ve ödeme işlemlerinin hiçbiri için komut kaydetmez. Bu işlemler: sipariş açma,
  servis bilgisini değiştirme, satır ekleme, satır çıkarma, mutfağa gönderme, hazırlamaya başlama,
  hazır işaretleme, teslim işaretleme, doğrudan teslim, satır iptali, ikram, fire, ödeme, indirim,
  sipariş kapatma, sipariş iptali.
- R1b. Kutu, bu işlemlerin değiştirdiği siparişi ve ödemeyi olay olarak yazar (spec 0009'daki yakalama).
- R1c. Kutu, yeni yoldan akan stok hareketini olay olarak yazar.
- R1d. Kutu, eski yoldan giden bir komutun içinde yazılan stok hareketi için olay yazmaz.
- R1e. Kutu, kasa oturumu, kasa hareketi, iş günü ve envanter belgeleri (sayım, transfer, üretim,
  mal kabul, tedarikçi iadesi) için olay yazmaz. Bunlar eski yoldan akmaya devam eder.
- R1f. Yeni yol açma kapama ayarı olmadan çalışır. Kutuda ve bulutta yeni yolu kapatan bir ayar
  yoktur. (Karar K5.)
- R1g. Kutuda sipariş ve ödeme işlemlerinin zamanı (oluşturma, satır, ödeme, kapanış zamanları)
  bugünkü gibi kutunun bulutla hizalı saatinden alınır. Komut kaydının kalkması bu zamanı değiştirmez.

### R2 — Gönderim sırası iki yol arasında korunur

Geçiş süresince bazı işlemler eski yoldan, bazıları yeni yoldan akar. Eski yoldan akan bazı
işlemler bulutta yeniden çalışırken yeni yoldan gelen verilere bakar: kasa kapanışı beklenen nakdi
ödemelerden hesaplar, gün sonu açık sipariş arar, stok sayımı teorik miktarı malzeme bakiyesinden
alır. Bu yüzden:

- R2a. Kutu bir komutu, gönderim sırasında ondan önce gelen bütün olaylar bulutta kabul edilmeden göndermez.
- R2b. Kutu bir olayı, gönderim sırasında ondan önce gelen bütün komutlar bulutta kabul edilmeden göndermez.
- R2c. Bu sıra şube başınadır. Bekletilen ya da kalıcı reddedilen bir olay, aynı şubenin arkasındaki
  komutlarını da bekletir. Bu, eski yol tamamen kaldırılana kadar (REST-356) kabul edilen bir
  sınırlamadır. (Karar K1.)
- R2d. Aynı yolun kendi içindeki sıra kuralları değişmez: komutlar bugünkü sırayla, olaylar akış
  sırasıyla gider.
- R2e. Bir olayın arkasındaki komutları beklettiği durum kanal sağlığında ayrı bir sayı olarak
  gösterilmez; bugünkü bekleyen ve dead-letter sayıları yeterlidir.

### R3 — Bulutta malzeme bakiyesi kutudakiyle aynı olur

- R3a. Bulut, kutudan gelen stok hareketini yazınca o şubedeki malzemenin
  eldeki miktarını hareketin miktarı kadar değiştirir. (Karar K2.)
- R3b. Hareketin bağlı olduğu partinin miktarı aynı ölçüde değişir.
- R3c. Kutunun partisiz tüketim için oluşturduğu parti bulutta yoksa bulutta da oluşur.
- R3d. Malzemenin birim maliyeti kutudaki hesapla aynı olur. Satır iptalinde tüketim geri alınırken
  kutu birim maliyeti yeniden hesaplıyorsa bulut da aynı sonucu üretir.
- R3e. Bulut bu hareketler için tüketimi ve parti seçimini kendisi yeniden hesaplamaz; kutunun
  kararını uygular. Stok eksiye düşse de hareket reddedilmez.
- R3f. Aynı olay ikinci kez gelirse bakiye ikinci kez değişmez.

### R4 — Stok hareketi bulutta doğru sipariş satırını gösterir

- R4a. Bir sipariş satırının yarattığı stok hareketi, ait olduğu sipariş satırını bulutta da tanınan satır
  anahtarıyla taşır.
- R4b. Kutudaki tüketim planı kutuda kalır ve buluta gitmez. Satır bağlantısı değiştirilmez. (Karar K4.)

### R5 — Kapanmış siparişin sonraki olayı takılmaz

- R5a. Bulut, kapanmış bir siparişin, siparişin kendi şubesinden gelen sonraki olayını uygular.
  Bulutun kapanışta sahipliği kendine alması bu olayı bekletmez. (Karar K3.)
- R5b. Aynı kural iptal edilmiş sipariş için de geçerlidir.
- R5c. Başka şubeden gelen olay bugünkü gibi reddedilir ya da bekletilir (spec 0009 kuralları değişmez).

### R6 — Siparişin eski yolu kaldırılır

- R6a. Bulut, sipariş ve ödeme için gelen eski biçimli komutu yeniden çalıştırmaz; komutu açık bir
  nedenle kalıcı olarak reddeder. (Karar K6.)
- R6b. Siparişin eski yoluna özgü bütün davranış kaldırılır: komutun yeniden çalıştırılması,
  sonucun kutununkiyle karşılaştırılması, katalog koruması, sipariş satırı kimliği eşlemesi,
  sipariş ve sipariş tüketimi kodundaki replay dalları.
- R6c. Kasa oturumu, iş günü ve envanter belgelerinin eski yolu ve bu yolun ortak altyapısı
  çalışmaya devam eder.

### R7 — Kutusu olmayan şube etkilenmez

- R7a. Kutusu olmayan şubede sipariş, ödeme ve stok tüketimi bulutta bugünkü gibi çalışır: tüketim
  bulutta hesaplanır ve malzeme bakiyesi bulutta düşer.
- R7b. Kutusu olan şubede sahipliği buluta geçmiş bir sipariş bulutta düzenlenirse tüketim bugünkü
  gibi bulutta hesaplanır ve malzeme bakiyesi bulutta düşer.

## Constraints & out of scope

- Sistem production'da değildir. Kutularda eski biçimde bekleyen sipariş komutu için boşaltma ya da
  dönüştürme yapılmaz; geliştirme kutuları yeniden kurulabilir.
- Kasa oturumu, kasa hareketi ve iş günü (REST-354), envanter belgeleri ve eski yoldan giden komutların içinde yazılan
  stok hareketleri (REST-355), eski yolun ortak altyapısının sökümü (REST-356) bu işe girmez.
- Kutuda gönderilmiş olayların saklama süresi, fiyatın katalogdan farklı olması işareti ve mutabakat
  ekranı (REST-300 / FED-181) bu işe girmez.
- Olay tiplerinin şema sürümü değişmez. Sipariş satırına bağlı stok hareketine eklenen satır anahtarı
  spec 0008'deki "yeni alan" kuralına uyar.
- Tek şema ve tek migration seti kuralı korunur.
- Siparişin eski yolunu sınayan testler, sınadıkları davranışla birlikte kaldırılır. Bu kaldırma,
  testi geçirmek için yapılan bir zayıflatma değildir; her kaldırılan test planda listelenir.
- Kutu ile bulut arasında taşınan verinin kiracı ve şube sınırı spec 0009'daki gibidir; bu iş sınırı
  gevşetmez.

## Acceptance criteria

**Kutu: hangi yol**
- [ ] AC-1 — Kutuda R1a'daki 16 işlemin her biri çalıştırıldığında kutunun komut outbox'ına kayıt yazılmaz.
- [ ] AC-1b — Kutu saati ABP saatinden farklıyken kutuda sipariş açılıp ödeme alındığında siparişin oluşturma zamanı ve ödeme zamanı kutu saatinden alınır.
- [ ] AC-2 — Kutuda sipariş açılıp satır eklendiğinde olay outbox'ına o sipariş için bir olay yazılır.
- [ ] AC-3 — Kutuda ödeme alındığında olay outbox'ına ödeme için bir olay yazılır.
- [ ] AC-4 — Kutuda bir satır mutfağa gönderilip tüketim oluştuğunda her satış tüketimi hareketi için bir olay yazılır.
- [ ] AC-5a — Kutuda tüketimi yapılmış bir satır iptal edildiğinde tüketimin geri alınma hareketi için bir olay yazılır.
- [ ] AC-5b — Aynı iptalin fire hareketi için bir olay yazılır.
- [ ] AC-6 — Kutuda elle fire komutuyla bir stok hareketi yazıldığında olay yazılmaz ve komut bugünkü gibi kaydedilir.
- [ ] AC-6a — Kutuda satış tüketimi sırasında son kullanma tarihi geçmiş partinin firesi oluştuğunda bu fire için bir olay yazılır.
- [ ] AC-7a — Kutuda kasa oturumu açılıp kapatıldığında olay yazılmaz ve komutlar bugünkü gibi kaydedilir.
- [ ] AC-7b — Kutuda iş günü açılıp kapatıldığında olay yazılmaz ve komutlar bugünkü gibi kaydedilir.
- [ ] AC-7c — Kutuda bir envanter belgesi (stok sayımı) işlendiğinde olay yazılmaz ve komutlar bugünkü gibi kaydedilir.
- [ ] AC-8 — Kutu ve bulut yapılandırmasında olay hattı için hiçbir ayar verilmediğinde AC-2'deki olay yazılır ve bulutta uygulanır.

**Gönderim sırası**
- [ ] AC-9 — Kutuda önce bir olay, sonra bir komut yazıldığında ve olay bulutta henüz kabul edilmemişken komut gönderilmez.
- [ ] AC-10 — Kutuda önce bir komut, sonra bir olay yazıldığında ve komut bulutta henüz kabul edilmemişken olay gönderilmez.
- [ ] AC-11 — Bulutta bekletilen bir olay, aynı şubenin ondan sonra yazılmış komutunun gönderilmesini durdurur.
- [ ] AC-12 — Bir şubenin bekletilen olayı başka bir şubenin komut ve olaylarını durdurmaz.
- [ ] AC-13 — Kutuda nakit ödeme alınıp kasa oturumu kapatıldığında bulutta kasa oturumu kutudaki beklenen nakitle kapanır.
- [ ] AC-14 — Kutuda sipariş kapatılıp iş günü kapatıldığında bulutta iş günü kapanışı açık sipariş nedeniyle reddedilmez.
- [ ] AC-15 — Kutuda satış tüketimi oluştuktan sonra stok sayımı başlatıldığında bulutta sayımın teorik miktarları kutudakiyle aynıdır.

**Bulut: malzeme bakiyesi**
- [ ] AC-16 — Satış tüketimi bulutta yazıldığında malzemenin eldeki miktarı kutudakiyle aynıdır.
- [ ] AC-17 — Satış tüketimi bulutta yazıldığında hareketin partisinin miktarı kutudakiyle aynıdır.
- [ ] AC-18 — Kutu partisiz tüketim için yeni parti oluşturduğunda bulutta aynı parti bulunur ve miktarı kutudakiyle aynıdır.
- [ ] AC-19 — Tüketimi yapılmış bir satır iptal edildikten sonra bulutta malzemenin eldeki miktarı kutudakiyle aynıdır.
- [ ] AC-20 — Tüketimi yapılmış bir satır iptal edildikten sonra bulutta malzemenin birim maliyeti kutudakiyle aynıdır.
- [ ] AC-21 — Bulutta bakiye tüketimi karşılamıyorsa hareket reddedilmez ve eldeki miktar eksiye düşer.
- [ ] AC-22 — Aynı stok hareketi olayı buluta ikinci kez geldiğinde malzemenin eldeki miktarı değişmez.

**Bulut: satır bağlantısı ve kapanmış sipariş**
- [ ] AC-23 — Bulutta bir sipariş satırının yarattığı stok hareketinin taşıdığı satır anahtarı, bulutta aynı siparişin aynı satırını gösterir.
- [ ] AC-24a — Bulutta kapanmış bir siparişin, kendi şubesinden gelen sonraki olayı uygulanır.
- [ ] AC-24b — Bulutta iptal edilmiş bir siparişin, kendi şubesinden gelen sonraki olayı uygulanır.
- [ ] AC-25 — Bulutta kapanmış bir siparişe başka şubeden gelen olay uygulanmaz.

**Eski yolun kaldırılması**
- [ ] AC-26 — Bulut, sipariş için eski biçimli bir komut aldığında komutu çalıştırmaz ve kalıcı retle bir neden kodu döner.
- [ ] AC-27 — Bulut, ödeme için eski biçimli bir komut aldığında komutu çalıştırmaz ve kalıcı retle bir neden kodu döner.
- [ ] AC-28 — Sipariş modülünün domain ve uygulama projelerinde ve sipariş tüketimi kodunda replay bağlamı için yapılan arama sonuç vermez.
- [ ] AC-29 — Bulut, kasa oturumu için eski biçimli bir komutu bugünkü gibi yeniden çalıştırır.

**Kutusu olmayan şube**
- [ ] AC-30 — Kutusu olmayan şubede bulutta satır mutfağa gönderildiğinde tüketim bulutta hesaplanır ve malzeme bakiyesi düşer.
- [ ] AC-30b — Kutusu olan şubede sahipliği buluta geçmiş bir siparişte bulutta satır mutfağa gönderildiğinde tüketim bulutta hesaplanır ve malzeme bakiyesi düşer.

**Eşitlik ve uçtan uca kanıt**
- [ ] AC-31 — Eşitlik testinde indirimli, iki ödemeli, bir satırı iptal edilmiş ve kapanmış bir sipariş kutuda ve bulutta alan alan aynıdır.
- [ ] AC-32 — Eşitlik testinde AC-31'deki siparişin stok hareketleri ve malzeme bakiyesi kutuda ve bulutta aynıdır.
- [ ] AC-33 — VM'de kutu ile bulut arasında bir satış (sipariş, ödeme, mutfağa gönderme, kapanış), kasa kapanışı ve gün sonu yapıldığında bulutta sipariş, ödeme, stok hareketleri ve malzeme bakiyesi kutudakiyle aynıdır.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale
- [ ] Docs / ADRs updated if behavior or architecture changed (`modules/restaurant.sync/SYNC-EVENTS.md`, `docs/analysis/sync-donusum-plani.md`)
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
