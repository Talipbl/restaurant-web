# Spec 0012 — Kasa oturumu ve iş günü yalnız yeni yukarı kanaldan akar

- Status: Shipped
  <!-- 2026-10-11'de Talip'in kararıyla kapatıldı. İki inceleme turu yapıldı; bulguların hepsi gerçek, düzeltildi
       (triyaj plan 0012 sonunda). VERIFY'da AC-28 dolaylı kanıtla, AC-20 sınırlı duyarlılıkla kabul edildi;
       AC-37 VM gözlemi ve ona bağlı AC-24'ün tam kanıtı kabul edilerek kapatıldı ve
       docs/analysis/sync-bekleyen-bulgular.md B32'ye yazıldı. -->
- Approved by / on: Talip, 2026-10-10 (dört karar: K1 kapanış olayı kutuda, şube sırasında önceki bütün olaylar kabul edilene kadar gönderilmez — Jira'daki "projektörde bekler" ifadesinden bilinçli sapma · K2 gün sonu raporunu bulut kendi verisinden üretir · K3 kasa farkı işareti kapanış fotoğrafının toplamlarını bulutun toplamlarıyla karşılaştırır, kutunun bahşiş kuralıyla · K4 eski biçimli kasa ve iş günü komutu kalıcı ret alır; öz-eleştiriden: AC-24 eşitliği ciro, ödeme dağılımı ve sipariş sayısıyla sınırlı)
  Revizyon 1 — Talip, 2026-10-10, build sapması 1'in onayıyla (R-10): kasa hareketi, bağlı olduğu oturum bulutta yoksa bekler; başka şubenin oturumunu gösterirse kalıcı ret alır (R5d, AC-31a, AC-31b). Önceki not "kasa hareketi oturumdan önce yazılabilir" geçersiz.
- Mode: lite
- Plan: `specs/plans/0012-plan.md`
- Source: REST-354 (epic REST-347, faz F6; karar: `docs/decisions/0012-senkron-olgu-outbox-toleransli-okuma.md`).
  Spec 0011'in (REST-353) deseni.

## Intent

Şube kutusunun açıp kapattığı kasa oturumu, kasaya girip çıkan nakit hareketleri ve iş günü buluta
yalnız son durum olarak gitmeli. Bulut bunları yeniden hesaplamadan yazmalı. Bugün bulut kasa
kapanışını yeniden çalıştırıyor ve beklenen nakdi kendi ödemelerinden hesaplıyor; sonuç kutununkinden
farklıysa kapanışı kalıcı olarak reddediyor ve şubenin kuyruğu duruyor. Yeni yolda kutunun değeri
uygulanır; fark varsa yalnız mutabakat işareti açılır. İş günü kapanışı bulutta, o günün kutudan
gelen bütün sipariş ve kasa verisi yansıtılmadan uygulanmaz. Sistem production'da olmadığı için
gölge mod, pilot ve şube şube geçiş yapılmaz; kasa ve iş gününün eski yolu silinir. Envanter
belgeleri bu işte yeni yola geçmez (REST-355).

## Terimler

Spec 0008, 0009 ve 0011'deki terimler (olay, gövde, zarf, akış, projektör, mutabakat işareti, eşitlik
testi, eski yol, yeni yol, yeni yola geçmiş tip, gönderim sırası) aynı anlamla kullanılır. Ek olarak:

- **Kasa tipleri:** kasa oturumu, kasa hareketi ve iş günü.
- **Kapanış olayı:** kapanmış kasa oturumunu ya da kapanmış iş gününü taşıyan olay.
- **Kapanış fotoğrafı:** kasa oturumu kapanırken kutunun kaydettiği toplamlar: nakit, kart, yemek
  kartı, diğer ödemeler, nakit bahşiş, kasaya giren ve kasadan çıkan nakit, bahşişin nakde sayılıp
  sayılmadığı.
- **Gün sonu raporu:** iş günü kapanınca üretilen satış, ödeme ve kasa özeti.

## Requirements

### R1 — Kasa tipleri yalnız yeni yoldan akar

- R1a. Kutu şu işlemler için komut kaydetmez: kasa oturumu açma, kasa oturumu kapatma, kasa hareketi
  ekleme, iş günü açma, iş günü kapatma.
- R1b. Kutu bu işlemlerin değiştirdiği kasa oturumunu, kasa hareketini ve iş gününü olay olarak yazar.
- R1c. Bu işlemlerin zamanı (açılış, kapanış, hareket zamanı) bugünkü gibi kutunun bulutla hizalı
  saatinden alınır.
- R1d. İş gününün tarihi kutunun hesapladığı tarihtir; bulut tarihi kendi gün başlangıç saatine göre
  yeniden hesaplamaz.
- R1e. Envanter belgeleri ve elle stok hareketi eski yoldan akmaya devam eder (REST-355).

### R2 — Kapanış olayı, şubenin önceki bütün olayları yansıtılmadan uygulanmaz

- R2a. Kapanış olayı bulutta, gönderim sırasında ondan önce gelen aynı şubenin bütün olayları bulutta
  kabul edilmeden uygulanmaz. (Karar K1: bekleme kutuda, gönderimde yapılır.)
- R2b. Kapanış olayı beklerken yalnız kendi akışı durur. Aynı şubenin öteki akışları (sipariş, ödeme,
  stok hareketi, başka kasa oturumları) gönderilmeye devam eder.
- R2c. Açılış olayı ve kasa hareketi olayı bu kurala girmez; bugünkü akış sırası kuralıyla gider.
- R2d. Spec 0011'deki komut ve olay arasındaki gönderim sırası kuralı değişmez. Envanter komutları
  bulutta iş gününün açık olmasını bekler; bu kural iş günü olaylarını da kapsar.

### R3 — Kasa kapanışının farkı yeniden hesaplanıp reddedilmez

- R3a. Bulut kapanmış kasa oturumunun beklenen nakdini, sayılan nakdini, farkını ve kapanış fotoğrafını
  kutudan geldiği gibi yazar.
- R3b. Bulut kendi ödeme ve kasa hareketi kayıtlarından kapanış fotoğrafının toplamlarını hesaplar.
  Bir toplam kutununkinden farklıysa olay yine uygulanır ve bir mutabakat işareti açılır. (Karar K3.)
- R3c. İşaret, farklı olan toplamların adını, kutunun değerini ve bulutun değerini taşır.
- R3d. Bulutun hesabı kutunun bahşiş kuralını kullanır (kapanış fotoğrafındaki "bahşiş nakde sayılır"
  değeri); bulutun o anki ayarını kullanmaz.
- R3e. Toplamlar aynıysa işaret açılmaz.
- R3f. Aynı kapanış olayı ikinci kez gelirse ikinci bir işaret açılmaz.

### R4 — Gün sonu raporu bulutta kendi verisinden üretilir

- R4a. Bulut kutudan gelen kapanmış iş gününü ilk kez yazarken o gün için gün sonu raporunu kendi
  yansıttığı verilerden üretir. (Karar K2.)
- R4b. Kutunun ürettiği gün sonu raporu buluta gitmez; kutuda kalır.
- R4c. Aynı kapanış olayı ikinci kez gelirse rapor ikinci kez üretilmez.
- R4d. Gün sonu raporunu yeniden hesaplama bulutta bugünkü gibi çalışır.

### R5 — Sahiplik

- R5a. Kutuda açılan kasa oturumu ve iş günü bulutta da şubenin sahipliğinde yazılır.
- R5b. Kapanış olayı uygulanınca bulut sahipliği kendine alır (bugünkü davranış).
- R5c. Başka şubeden gelen olay spec 0009'daki kurallarla reddedilir ya da bekletilir.
- R5d. Kasa hareketi, bağlı olduğu kasa oturumu bulutta yoksa bekler. Oturum başka şubenin kaydıysa hareket kalıcı ret alır ve yazılmaz.

### R6 — Kasa tiplerinin eski yolu kaldırılır

- R6a. Bulut kasa oturumu ve iş günü için gelen eski biçimli komutu yeniden çalıştırmaz; açık bir
  nedenle kalıcı olarak reddeder. (Karar K4.)
- R6b. Kasa tiplerinin eski yoluna özgü davranış kaldırılır: komutun yeniden çalıştırılması,
  sonucun kutununkiyle karşılaştırılmasındaki kasa ve iş günü alanları, komut kabulünde sahiplik
  devri, kasa ve iş günü kodundaki replay dalları.
- R6c. Envanter belgelerinin eski yolu ve ortak altyapı çalışmaya devam eder.

### R7 — Kutusu olmayan şube etkilenmez

- R7a. Kutusu olmayan şubede kasa oturumu, kasa hareketi, iş günü ve gün sonu raporu bulutta bugünkü
  gibi çalışır. Kasa kapanışında beklenen nakit bulutta hesaplanır.

## Constraints & out of scope

- Sistem production'da değildir. Kutularda eski biçimde bekleyen kasa ve iş günü komutu için
  boşaltma ya da dönüştürme yapılmaz.
- Envanter belgeleri ve eski yoldan giden stok hareketleri (REST-355), eski yolun ortak altyapısının
  sökümü (REST-356), mutabakat ekranı (REST-300 / FED-181) bu işe girmez.
- Olay tiplerinin şema sürümü değişmez. Kasa tipleri spec 0009'dan beri kayıtlıdır.
- Tek şema ve tek migration seti kuralı korunur.
- Kasa tiplerinin eski yolunu sınayan testler, sınadıkları davranışla birlikte kaldırılır; her
  kaldırılan test planda listelenir.
- Kiracı ve şube sınırı spec 0009'daki gibidir; bu iş sınırı gevşetmez.
- Bekleyen ya da kalıcı reddedilen bir sipariş veya ödeme olayı, arkasındaki kapanış olaylarını da
  bekletir. Bu, R2'nin kabul edilen sonucudur.

## Acceptance criteria

**Kutu: hangi yol**
- [ ] AC-1 — Kutuda R1a'daki 5 işlemin her biri çalıştırıldığında kutunun komut outbox'ına kayıt yazılmaz.
- [ ] AC-2 — Kutuda kasa oturumu açıldığında olay outbox'ına o oturum için bir olay yazılır.
- [ ] AC-3 — Kutuda kasa hareketi eklendiğinde olay outbox'ına o hareket için bir olay yazılır.
- [ ] AC-4 — Kutuda kasa oturumu kapatıldığında olay outbox'ına o oturum için kapanmış durumu taşıyan bir olay yazılır.
- [ ] AC-5 — Kutuda iş günü açıldığında olay outbox'ına o gün için bir olay yazılır.
- [ ] AC-6 — Kutuda iş günü kapatıldığında olay outbox'ına o gün için kapanmış durumu taşıyan bir olay yazılır.
- [ ] AC-7 — Kutuda iş günü kapatıldığında gün sonu raporu için olay yazılmaz.
- [ ] AC-8 — Kutu saati ABP saatinden farklıyken kutuda kasa oturumu açılıp kapatıldığında açılış ve kapanış zamanı kutu saatinden alınır.
- [ ] AC-9 — Kutuda bir envanter belgesi işlemi çalıştırıldığında komut bugünkü gibi kaydedilir.

**Kapanış olayının beklemesi**
- [ ] AC-10 — Kutuda şube sırasında kasa kapanış olayından önce gönderilmemiş bir ödeme olayı varken kapanış olayı gönderilmez.
- [ ] AC-11 — Aynı durumda ödeme olayı bulutta kabul edilince kapanış olayı gönderilir.
- [ ] AC-12 — Kutuda şube sırasında iş günü kapanış olayından önce gönderilmemiş bir sipariş olayı varken kapanış olayı gönderilmez.
- [ ] AC-13 — Kapanış olayı beklerken aynı şubenin bir sipariş olayı gönderilir.
- [ ] AC-14 — Kapanış olayından önce kalıcı reddedilmiş bir olay varken kapanış olayı gönderilmez.
- [ ] AC-15 — Kasa oturumu açılış olayı, kendinden önce gönderilmemiş bir sipariş olayı varken gönderilir.
- [ ] AC-16 — Başka şubenin gönderilmemiş olayı bu şubenin kapanış olayını bekletmez.

**Bulut: kasa kapanışı**
- [ ] AC-17 — Kutunun beklenen nakdi bulutun kendi hesabından farklı bir kapanış olayı bulutta uygulanır; oturumun beklenen nakdi, sayılan nakdi ve farkı kutunun değeridir.
- [ ] AC-18 — AC-17'deki durumda bir mutabakat işareti açılır; işaret farklı toplamın adını, kutunun ve bulutun değerini taşır.
- [ ] AC-19 — Toplamları bulutunkiyle aynı olan kapanış olayında işaret açılmaz.
- [ ] AC-20 — Kapanış fotoğrafında bahşiş nakde sayılmazken buluttaki ayar "sayılır" olsa da toplamlar aynıysa işaret açılmaz.
- [ ] AC-21 — Aynı kapanış olayı ikinci kez geldiğinde ikinci bir işaret açılmaz.
- [ ] AC-22 — Kapanış olayı uygulanınca kasa oturumunun sahipliği buluta geçer.

**Bulut: iş günü ve gün sonu raporu**
- [ ] AC-23 — Kutudan gelen kapanmış iş günü bulutta ilk kez yazılınca o gün için bir gün sonu raporu oluşur.
- [ ] AC-24 — AC-23'teki raporun ciro, ödeme dağılımı ve sipariş sayısı kutunun aynı gün için ürettiği raporla aynıdır.
- [ ] AC-25 — Aynı kapanış olayı ikinci kez geldiğinde ikinci bir rapor oluşmaz.
- [ ] AC-26 — İş günü bulutta kutunun hesapladığı iş tarihiyle yazılır; bulutun gün başlangıç saati farklı olsa da tarih değişmez.
- [ ] AC-27 — Kapanış olayı uygulanınca iş gününün sahipliği buluta geçer.
- [ ] AC-28 — Kutuda iş günü açıkken eski yoldan gelen bir envanter komutu bulutta iş günü kapalı diye reddedilmez.

**Eşitlik ve sınır**
- [ ] AC-29 — Eşitlik testinde kutuda açılıp hareket eklenip kapatılan kasa oturumu ve kasa hareketi bulutta alan alan aynıdır.
- [ ] AC-30 — Eşitlik testinde kutuda açılıp kapatılan iş günü bulutta alan alan aynıdır.
- [ ] AC-31a — Başka şubenin kasa oturumunu gösteren kasa hareketi olayı kalıcı ret alır.
- [ ] AC-31b — Oturumu bulutta henüz olmayan kasa hareketi olayı geçici ret alır; oturum yazıldıktan sonra aynı olay kabul edilir.

**Eski yol**
- [ ] AC-32a — Bulut eski biçimli kasa oturumu komutunu kalıcı retle karşılar ve neden kodu bunu söyler.
- [ ] AC-32b — Bulut eski biçimli iş günü komutunu kalıcı retle karşılar ve neden kodu bunu söyler.
- [ ] AC-33 — Kasa ve iş günü kodunda replay dalı kalmaz (kod araması).
- [ ] AC-34 — Envanter belgelerinin eski yol testleri yeşil kalır.

**Kutusu olmayan şube**
- [ ] AC-35 — Kutusu olmayan şubede bulutta kasa oturumu kapatılınca beklenen nakit bulutta hesaplanır.
- [ ] AC-36 — Kutusu olmayan şubede bulutta iş günü kapatılınca gün sonu raporu oluşur.

**Saha**
- [ ] AC-37 — VM'de kutuda gün açılıp satış yapılıp kasa kapatılıp gün kapatıldığında bulutta oturum, hareketler, gün ve gün sonu raporu kutudakiyle aynı görünür.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation) — AC-37 ve AC-24'ün tam kanıtı hariç, kabul edildi (B32)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale
- [x] Docs / ADRs updated if behavior or architecture changed (`modules/restaurant.sync/SYNC-EVENTS.md`, `docs/analysis/sync-donusum-plani.md` F6)
- [x] Learning pass done (`docs/conventions.md` "Öğrenme turu"): pitfall / ADR added, or "nothing new" stated
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (R5d, AC-31a/b: kasa hareketi oturumunu bekler, başka şubeninkini reddeder) |
| Fix rounds | 3 (inceleme 1, inceleme 2, VERIFY açıkları) |
| Review findings: real / noise | 8 / 0 (inceleme 1: 6, inceleme 2: 2) |
| Regressions introduced | 0 bilinen |
| Bugs escaped to production | — (sistem production'da değil) |
