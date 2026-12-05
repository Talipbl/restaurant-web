# Spec 0013 — Envanter belgeleri ve stok hareketleri yalnız yeni yukarı kanaldan akar

- Status: Shipped
  <!-- 2026-10-13'te Talip'in kararıyla kapatıldı. İki inceleme turu yapıldı; inceleme 1'de 7 gerçek bulgu düzeltildi,
       1'i belgelenerek kabul edildi, 1'i gürültü; inceleme 2 temizdi, iki küçük test notu eklendi. VERIFY'da 3 açık
       düzeltildi, 5'i kabul edildi; AC-43 VM gözlemi kabul edilerek kapatıldı (B37). Triyajlar plan 0013 sonunda. -->
- Approved by / on: Talip, 2026-10-11 (dört karar: K1 stok kartının birim maliyeti kutunun değeridir, hareket taşır; daha eski hareket maliyeti geri almaz · K2 stok hareketi parti numarası ve son kullanma gününü taşır · K3 transferin kutulara inmesi ve kutulu kaynağın iptalde stoğu geri yüklemesi ayrı iş (B33, B34); bu işte şube sınırı, taraf ve durum kuralı · K4 B31 kapsam dışı, bekleyen listede kalır)
- Mode: lite
- Plan: `specs/plans/0013-plan.md`
- Source: REST-355 (epic REST-347, faz F7; karar: `docs/decisions/0012-senkron-olgu-outbox-toleransli-okuma.md`).
  Spec 0011 (REST-353) ve spec 0012'nin (REST-354) deseni. Bekleyen bulgulardan B11, B13 ve B14 bu işin
  konusudur; B21'in sayım kısmı bu işle kalkar (`docs/analysis/sync-bekleyen-bulgular.md`).

## Intent

Şube kutusunun yaptığı envanter işlemleri (sayım, transfer, üretim, mal kabul, tedarikçi iadesi, elle
stok hareketi, gönderilmiş satınalma siparişinin kapatılması ve iptali) buluta yalnız son durum olarak
gitmeli. Bulut bunları yeniden çalıştırmamalı. Bugün bulut her envanter işlemini kendi bakiyesiyle
yeniden çalıştırıyor; sayımın teorik miktarı, transferin stok kontrolü ve üretimin bileşen maliyeti
bulutta kutununkinden farklı çıkabiliyor ve fark kuyruğu durdurabiliyor. Yeni yolda belge kutudaki
hâliyle yazılır; stok kartının bakiyesi ve birim maliyeti kutunun stok hareketlerinden uygulanır.
Reçete ve ürün maliyeti bulutun kendi türetmesidir. Bu işten sonra kutu buluta hiç komut göndermez.
Sistem production'da olmadığı için gölge mod ve şube şube geçiş yapılmaz; envanterin eski yolu
silinir. Eski yolun ortak altyapısı (komut ucu, replay kayıt defteri) REST-356'da sökülür.

## Terimler

Spec 0008, 0009, 0011 ve 0012'deki terimler (olay, gövde, zarf, akış, projektör, mutabakat işareti,
eşitlik testi, eski yol, yeni yol, yeni yola geçmiş tip, gönderim sırası, kapanış olayı) aynı anlamla
kullanılır. Ek olarak:

- **Envanter belgesi:** sayım, transfer, üretim emri, mal kabul ve tedarikçi iadesi.
- **Stok kartı:** bir malzemenin bir şubedeki bakiyesini ve birim maliyetini tutan kayıt (`Ingredient`).
- **Parti:** stok kartının parti numarası ve son kullanma günüyle ayrılan bölümü.
- **Birim maliyet:** stok kartının ağırlıklı ortalama maliyeti. Alış, transfer girişi, üretim çıktısı ve
  tedarikçi iadesinde değişir.
- **Satır anahtarı:** belge satırının kutuda üretilen ve iki veritabanında aynı olan kimliği (spec 0009,
  `OrderLine.LineKey` deseni).
- **Kaynak şube / hedef şube:** transferi oluşturup gönderen şube / teslim alan ya da iptal eden şube.

## Requirements

### R1 — Envanter işlemleri yalnız yeni yoldan akar

- R1a. Kutu şu 15 işlem için komut kaydetmez: sayım oluşturma, başlatma, satır yazma, onay, iptal;
  transfer oluşturma, gönderme, teslim alma, iptal; üretim emri oluşturma; mal kabul oluşturma;
  tedarikçi iadesi oluşturma; elle stok hareketi; satınalma siparişi kapatma ve iptal.
- R1b. Kutu bu işlemlerin değiştirdiği envanter belgesini ve satınalma siparişini son durum olarak olay
  yazar.
- R1c. Kutu bu işlemlerin yazdığı her stok hareketini ayrı olay olarak yazar.
- R1d. Merkezden şube komutuyla başlatılan envanter işlemi de aynı olayları üretir; olay merkez komutunu
  gösterir ve bulut komutu tamamlandı olarak işaretler.
- R1e. Belge numarası, işlem zamanı ve belge kimliği kutuda üretilir; bulut bunları yeniden üretmez.

### R2 — Belge satırları iki veritabanında eşlenir

- R2a. Beş envanter belgesinin her satırı bir satır anahtarı taşır. Bulut satırı satır anahtarıyla eşler.
- R2b. Bu beş belgenin olayı bulutta "satır anahtarı yok" diye bekletilmez.
- R2c. Tedarikçi iadesi satırı, iade edilen mal kabul satırını satır anahtarıyla da gösterir. Bulutta iade
  satırı, bulutun kendi mal kabul satırını gösterir.
- R2d. Satınalma siparişinin satırını kutu oluşturmaz; satır iki veritabanında aynı kimliği taşır. Bulut
  sipariş satırını bu kimlikle eşler.

### R3 — Bulut stok kartını kutunun hareketlerinden uygular

- R3a. Bulut kutudan gelen her stok hareketinin miktarını şubenin stok kartına ve hareketin partisine
  uygular (spec 0011'deki kural). Bakiye eksiye düşse de hareket uygulanır.
- R3b. Bulut stok kartının birim maliyetini yeniden hesaplamaz; kutunun hareketten sonraki birim
  maliyetini yazar. (Karar K1.)
- R3c. Birim maliyeti değiştiren bir hareket bulutta, aynı kartın daha sonra yapılmış bir hareketinden
  sonra uygulanırsa kartın birim maliyetini geri almaz.
- R3d. Birim maliyet değişince bulut maliyet geçmişine bir kayıt yazar ve o malzemeyi kullanan reçete ve
  ürünlerin maliyetini yeniden hesaplar.
- R3e. Bulut, kutunun parti numarası ve son kullanma günüyle açtığı partiyi aynı numara ve günle açar.
  (Karar K2.)
- R3f. Aynı stok hareketi ikinci kez gelirse bakiye, parti ve birim maliyet ikinci kez değişmez.

### R4 — Belgeler bulutta yeniden çalıştırılmaz

- R4a. Bulut sayımın teorik miktarını, farkını ve maliyetini kutudan geldiği gibi yazar.
- R4b. Bulut üretim emrinin bileşen miktarlarını ve maliyetini kutudan geldiği gibi yazar.
- R4c. Bulut mal kabulün ve tedarikçi iadesinin miktar ve fiyatlarını kutudan geldiği gibi yazar.
- R4d. Stok sayımının şubeyi dondurması kutuda kalır; bulut kutulu şubeyi sayım için dondurmaz.

### R5 — Satınalma siparişi

- R5a. Kutu, gönderilmiş siparişe yazdığı her değişikliği (mal kabulde teslim miktarı, tam teslimde
  kapanış, elle kapatma, iptal) siparişin son durumu olarak olay yazar.
- R5b. Bulut, kendinde olmayan bir siparişin olayını kalıcı retle karşılar: kutu sipariş oluşturmaz.
- R5c. Bulut, gönderilmemiş durumdaki bir siparişe gelen olayı kalıcı retle karşılar: gönderime kadar
  siparişin yazarı buluttur (ADR 0011).
- R5d. Başka şubenin siparişine gelen olay spec 0009'daki kuralla kalıcı ret alır.

### R6 — Transfer

- R6a. Bulut transfer olayını yalnız kaynak ya da hedef şubesi olayı gönderen kutunun şubesi olduğunda
  uygular. İkisi de değilse olay kalıcı ret alır. (Bugün transferde şube sınırı denetlenmiyor: transfer
  belgesinin tek bir şube alanı yok.)
- R6b. Kaynak şubenin kutusu transferi yalnız taslak ve gönderilmiş durumda yazabilir.
- R6c. Hedef şubenin kutusu transferi yalnız teslim alınmış ve iptal edilmiş durumda yazabilir.
- R6d. Bulut transferin durumunu geri götürmez: teslim alınmış ya da iptal edilmiş transfere gelen
  taslak ya da gönderilmiş durumu uygulanmaz.
- R6e. Kutu yalnız kendi şubesinin stok kartına hareket yazar. Hedef şubenin kutusu gönderilmiş transferi
  iptal edince kaynak şubenin stoğunu kendisi geri yüklemez.
- R6f. Gönderilmiş transfer hedef kutuda iptal edilince kaynak şubenin stoğu şöyle geri yüklenir:
  kaynak şubenin kutusu yoksa bulut geri yükler; kaynak şubenin kutusu varsa bulut stoğa dokunmaz ve
  bir mutabakat işareti açar. (Karar K3.)

### R7 — Envanterin eski yolu kaldırılır

- R7a. Bulut envanter işlemleri için gelen eski biçimli komutu yeniden çalıştırmaz; açık bir nedenle
  kalıcı olarak reddeder.
- R7b. Envanter kodundaki replay dalları kaldırılır: kimliğin, belge numarasının ve zamanın komuttan
  alınması, eksi stok kararının ve stok kontrolünün replay'de atlanması, replay'de eksiye düşmenin
  günlüğe yazılması.
- R7c. Eski yolun ortak altyapısı (komut ucu, replay kayıt defteri, sonuç karşılaştırması, komut
  yakalayıcısı, `ReplayContext`) bu işte kalır; REST-356'da sökülür.

### R8 — Kutusu olmayan şube etkilenmez

- R8a. Kutusu olmayan şubede bütün envanter işlemleri bulutta bugünkü gibi çalışır: birim maliyet,
  parti seçimi, stok kontrolü ve sayımın dondurması bulutta yapılır.

## Constraints & out of scope

- Sistem production'da değildir. Kutularda eski biçimde bekleyen envanter komutu için boşaltma ya da
  dönüştürme yapılmaz; geliştirme kutuları yeniden kurulur. Mevcut belge satırlarına satır anahtarı
  her veritabanında ayrı üretilir; kutu ile bulutta aynı belgenin eski satırları eşleşmez. Bu yüzden
  kutular yeni şemayla yeniden kurulur.
- Transferin hedef kutuya ve kaynak kutuya inmesi (aşağı kanal) bu işe girmez. Bugün kutu, başlangıç
  paketinden sonra oluşan transferi görmez. Kaynak şubesi kutulu bir transferin bulutta hedef şube
  tarafından iptal edilmesi bugünkü gibi çalışır. İkisi bekleyen bulgu olarak yazıldı (B33, B34) ve REST-358 olarak açıldı.
  (Karar K3.)
- Ödemenin kasa oturumu bağının denetimi (B31) bu işe girmez. (Karar K4.)
- Eski yolun ortak altyapısının sökümü (REST-356) ve mutabakat ekranı (REST-300 / FED-181) bu işe
  girmez.
- Mevcut olay tiplerinin şema sürümü değişmez. Satır anahtarı ve yeni alanlar şema anlık görüntüsüne ve
  altın örneklere girer; satınalma siparişi yeni bir olay tipi olarak sürüm 1 ile kaydedilir.
- Tek şema ve tek migration seti kuralı korunur.
- Envanterin eski yolunu sınayan testler, sınadıkları davranışla birlikte kaldırılır; her kaldırılan test
  planda listelenir.
- Kiracı ve şube sınırı spec 0009'daki gibidir; bu iş sınırı gevşetmez. R6a transfer için sınırı
  daraltır.
- Birim maliyet bulutta sıra farkından etkilenmez (R3c), ama kutuda hiç hareket görmeyen bir maliyet
  değişikliği buluta gitmez: birim maliyet yalnız stok hareketiyle taşınır.

## Acceptance criteria

**Kutu: hangi yol**
- [ ] AC-1 — Kutuda R1a'daki 15 işlemin her biri çalıştırıldığında kutunun komut outbox'ına kayıt yazılmaz.
- [ ] AC-2 — Kutuda sayım oluşturulduğunda olay outbox'ına o sayım için bir olay yazılır.
- [ ] AC-3 — Kutuda sayım onaylandığında olay outbox'ına sayımın onaylanmış durumu ve her fark satırı için bir stok hareketi olayı yazılır.
- [ ] AC-4 — Kutuda transfer gönderildiğinde olay outbox'ına transferin gönderilmiş durumu ve kaynak şubenin her stok hareketi için bir olay yazılır.
- [ ] AC-5 — Kutuda üretim emri oluşturulduğunda olay outbox'ına üretim emri, her bileşen çıkışı ve üretim çıktısı için olay yazılır.
- [ ] AC-6 — Kutuda mal kabul oluşturulduğunda olay outbox'ına mal kabul, satınalma siparişi ve her stok girişi için olay yazılır.
- [ ] AC-7 — Kutuda tedarikçi iadesi oluşturulduğunda olay outbox'ına iade ve her stok çıkışı için olay yazılır.
- [ ] AC-8 — Kutuda elle stok hareketi yazıldığında olay outbox'ına her hareket için bir olay yazılır.
- [ ] AC-9a — Kutuda gönderilmiş satınalma siparişi kapatıldığında olay outbox'ına siparişin kapanmış durumu yazılır.
- [ ] AC-9b — Kutuda gönderilmiş satınalma siparişi iptal edildiğinde olay outbox'ına siparişin iptal edilmiş durumu yazılır.
- [ ] AC-10 — Merkezden şube komutuyla başlatılan bir mal kabulün olayı bulutta uygulanınca merkez komutu tamamlandı olur.
- [ ] AC-11 — Kutu saati ABP saatinden farklıyken kutuda sayım başlatıldığında başlama zamanı kutu saatinden alınır.

**Satır anahtarı**
- [ ] AC-12 — Beş envanter belgesinin olayı bulutta "satır anahtarı yok" diye bekletilmez.
- [ ] AC-13 — Kutuda bir satırı değişen sayımın ikinci olayı bulutta aynı satırı günceller; satır sayısı artmaz.
- [ ] AC-14 — Bulutta yansıtılan tedarikçi iadesinin satırı, bulutun aynı mal kabul satırını gösterir.
- [ ] AC-15 — Bulutta satırları farklı kimliklerle başlamış iki şubenin aynı numaralı satırları birbirinin üzerine yazılmaz.

**Bulut: stok kartı**
- [ ] AC-16 — Kutudan gelen alış hareketi uygulanınca buluttaki stok kartının birim maliyeti kutunun hareketten sonraki birim maliyetidir.
- [ ] AC-17 — Kutudan gelen tedarikçi iadesi hareketi uygulanınca buluttaki birim maliyet kutununkidir.
- [ ] AC-18 — Aynı kartın daha sonra yapılmış bir alışı bulutta önce uygulanmışsa, daha önce yapılmış alış sonradan uygulanınca birim maliyet değişmez.
- [ ] AC-19 — Birim maliyeti değiştiren hareket uygulanınca bulutta maliyet geçmişine bir kayıt yazılır.
- [ ] AC-20 — Birim maliyeti değiştiren hareket uygulanınca bulutta o malzemeyi kullanan reçetenin maliyeti yeniden hesaplanır.
- [ ] AC-21 — Parti numarası ve son kullanma günü olan bir mal kabul hareketi bulutta partiyi aynı numara ve günle açar.
- [ ] AC-22 — Aynı stok hareketi olayı ikinci kez geldiğinde bakiye, parti miktarı ve birim maliyet değişmez.

**Bulut: belgeler**
- [ ] AC-23 — Kutuda teorik miktarı buluttakinden farklı olan bir sayım bulutta kutunun teorik miktarı ve farkıyla yazılır.
- [ ] AC-24 — Kutuda onaylanan tam sayım bulutta şubeyi dondurmaz.
- [ ] AC-25 — Bulutta bileşen maliyeti farklı olan bir üretim emri bulutta kutunun bileşen maliyetiyle yazılır.

**Satınalma siparişi**
- [ ] AC-26 — Bulutta olmayan bir satınalma siparişinin olayı kalıcı ret alır.
- [ ] AC-27 — Bulutta taslak durumdaki bir siparişe gelen olay kalıcı ret alır.
- [ ] AC-28 — Mal kabul olayından sonra bulutta siparişin satırlarındaki teslim miktarı kutununkidir.

**Transfer**
- [ ] AC-29 — Kaynağı ve hedefi başka şubeler olan bir transferin olayı kalıcı ret alır.
- [ ] AC-30 — Hedef şubenin kutusundan gelen gönderilmiş durumdaki transfer olayı kalıcı ret alır.
- [ ] AC-31 — Kaynak şubenin kutusundan gelen teslim alınmış durumdaki transfer olayı kalıcı ret alır.
- [ ] AC-32 — Bulutta teslim alınmış bir transfere sonradan gelen gönderilmiş durum uygulanmaz; transfer teslim alınmış kalır.
- [ ] AC-33 — Hedef kutu gönderilmiş transferi iptal edince kutuda kaynak şubenin stok kartına hareket yazılmaz.
- [ ] AC-34a — Kaynak şubesi kutusuz bir transfer hedef kutuda iptal edilince bulut kaynak şubenin stoğunu gönderilen miktar kadar geri yükler.
- [ ] AC-34b — Kaynak şubesi kutulu bir transfer hedef kutuda iptal edilince bulut kaynak şubenin stoğunu değiştirmez ve bir mutabakat işareti açar.

**Eşitlik**
- [ ] AC-35 — Eşitlik testinde kutuda oluşturulup başlatılıp onaylanan sayım bulutta alan alan aynıdır.
- [ ] AC-36 — Eşitlik testinde kutuda oluşturulan mal kabul ve güncellenen satınalma siparişi bulutta alan alan aynıdır.
- [ ] AC-37 — Eşitlik testinde kutuda oluşturulan tedarikçi iadesi, üretim emri ve transfer bulutta alan alan aynıdır.
- [ ] AC-38 — Eşitlik testinde kutuda bir senaryodan sonra stok kartlarının bakiyesi, birim maliyeti ve parti miktarları bulutta kutudakiyle aynıdır.

**Eski yol**
- [ ] AC-39 — Bulut eski biçimli bir envanter komutunu kalıcı retle karşılar ve neden kodu bunu söyler.
- [ ] AC-40 — Envanter uygulama ve domain kodunda `ReplayContext` ve `IsReplayingBranchDecision` kullanımı kalmaz (kod araması).

**Kutusu olmayan şube**
- [ ] AC-41 — Kutusu olmayan şubede bulutta mal kabul yapılınca birim maliyet bulutta hesaplanır.
- [ ] AC-42 — Kutusu olmayan şubede bulutta tam sayım başlatılınca şube dondurulur.

**Saha**
- [ ] AC-43 — VM'de kutuda mal kabul, sayım ve üretim yapıldığında bulutta belgeler, stok kartlarının bakiyesi ve birim maliyeti kutudakiyle aynı görünür.

## Definition of Done
- [x] Every acceptance criterion mapped to proof (test or reproducible observation) — AC-43 ve AC-5'in saha kanıtı hariç, kabul edildi (B37)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale
- [x] Docs / ADRs updated if behavior or architecture changed (`modules/restaurant.sync/SYNC-EVENTS.md`, `docs/analysis/sync-donusum-plani.md` F7, `docs/analysis/sync-satir-kimligi-envanteri.md`)
- [x] Learning pass done (`docs/conventions.md` "Öğrenme turu"): pitfall / ADR added, or "nothing new" stated
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 |
| Fix rounds | 3 (inceleme 1, inceleme 2 notları, VERIFY açıkları) |
| Review findings: real / noise | 9 / 1 (inceleme 1: 7 gerçek, 1 kabul, 1 gürültü; inceleme 2: 2 gerçek) |
| Regressions introduced | 0 bilinen (inceleme 1 bulgu 1 bu işle gelen hataydı, düzeltildi) |
| Bugs escaped to production | — (sistem production'da değil) |
