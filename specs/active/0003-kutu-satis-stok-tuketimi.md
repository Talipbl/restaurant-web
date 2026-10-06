# Spec 0003 — Kutuda satışın stok tüketimi (mini)

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0003-plan.md`
- Source: REST-341
- Supersedes: —

## Intent

Şube kutusunda stoğa doğrudan bağlı bir ürün içeren sipariş mutfağa gönderilemiyor; işlem sunucu
hatasıyla bitiyor. Bu iş kutuda satışı çalışır hâle getirir. Ayrıca kutuda yapılmış bir satışın
buluta aktarılırken stok yüzünden reddedilmesini ve bulutta yanlış reçete sürümüyle stok
düşülmesini önler. Kutu, satışın stok kararını verir; bulut bu kararı sonradan geri çevirmez.

## Terimler

- **Replay:** bulutun, kutudan gelen komutu kendi veritabanında yeniden çalıştırması
  (`docs/domain.md`).
- **Stoğa doğrudan bağlı ürün:** reçetesi olmayan, satıldığında tek bir stok kaleminden sabit
  miktar düşen ürün varyantı (ör. "Pepsi 330 ml" → 1 adet).
- **Menü ürünü:** başka ürünlerden oluşan ürün varyantı (ör. "Cheeseburger Menü").
- **Eksi stok ayarı:** kiracının "eksi stoğa izin ver" ayarı (`Inventory.AllowNegativeStock`,
  varsayılan kapalı).
- **Kutusuz şube:** aktif kutusu olmayan şube; satış doğrudan bulutta yapılır.
- **Dondurulmuş tüketim planı ayarları:** `Inventory.CaptureFrozenConsumptionPlans` ve
  `Inventory.UseFrozenConsumptionPlans` kiracı ayarları (ikisi de varsayılan kapalı). Açıkken bir
  satırın stok tüketimi satır eklenirken hesaplanıp saklanır; kapalıyken mutfağa gönderme anında
  güncel reçeteyle hesaplanır.

## Changed behavior

- [ ] CB-1 — Kutuda, stoğu yeterli olan stoğa doğrudan bağlı bir ürün mutfağa gönderildiğinde
  işlem başarılı olur ve kutuda o ürünün stok kaleminden bir satış hareketi oluşur.
- [ ] CB-2 — Kutuda, stoğu yeterli olan bir menü ürünü mutfağa gönderildiğinde işlem başarılı olur
  ve kutuda menünün her bileşeni için satış hareketi oluşur.
- [ ] CB-3 — Bulut, kutuda kabul edilmiş bir satışı replay ederken stok kaleminin bakiyesi satışa
  yetmediğinde satışı kabul eder ve bakiyeyi eksiye düşürür. Eksi stok ayarı kapalıyken de bu
  böyledir.
- [ ] CB-4a — CB-3'teki kural, replay edilen üretim emrinin hammadde tüketimine uygulanır.
- [ ] CB-4b — CB-3'teki kural, replay edilen manuel stok hareketine (satış ve fire tipleri)
  uygulanır.
- [ ] CB-4c — CB-3'teki kural, replay edilen transfer gönderimine uygulanır.
- [ ] CB-4d — CB-3'teki kural, replay edilen tedarikçi iadesine uygulanır (geliştirme sırasında
  eklendi, 2026-10-06 onaylandı).
- [ ] CB-5 — Replay'de bir stok kalemi eksiye düştüğünde bulut uygulama günlüğüne uyarı seviyesinde
  bir satır yazar. Satır şube, stok kalemi, eksik miktar ve komut kimliğini içerir.
- [ ] CB-6 — Dondurulmuş tüketim planı ayarları açıkken: kutuda satırın eklendiği andan sonra
  bulutta reçetenin yeni bir sürümü yayınlansa da, replay'de stok kutunun satırı eklerken
  kullandığı reçete sürümüyle düşer (BR-7).
- [ ] CB-6b — Reçete sürümü bilgisi taşımayan bir satış komutu (güncellenmemiş kutudan gelen)
  replay'de reddedilmez; stok bulutun replay anındaki reçetesiyle düşer (bugünkü davranış).
- [ ] CB-8 — Dondurulmuş tüketim planı ayarları kapalıyken, kutuda art arda yapılmış iki satışın
  bütün komutları replay'de kabul edilir: birinci satışın bulutta düşülen stoğu ikinci satışın
  komutlarını reddettirmez (geliştirme sırasında bulundu, 2026-10-06 onaylandı).
- [ ] CB-7 — Stoğa doğrudan bağlı olarak işaretli ama stok kalemi tanımsız bir ürün, tek başına ya
  da bir menünün bileşeni olarak, mutfağa gönderildiğinde işlem sunucu hatası vermez; hata kodu ve ürün varyantının kimliğini taşıyan bir
  iş hatası döner.

## Preserved behavior

- [ ] PB-1 — Kutusuz şubede eksi stok ayarı kapalıyken stok yetersizse mutfağa gönderme yetersiz
  stok hatasıyla reddedilir.
- [ ] PB-2 — Kutuda eksi stok ayarı kapalıyken stok yetersizse mutfağa gönderme yetersiz stok
  hatasıyla reddedilir. Satış kutuda reddedildiği için buluta hiç gitmez.
- [ ] PB-3 — Kutuda kabul edilen satış replay edildiğinde bulutta stok bir kez düşer ve düşülen
  miktar kutuda düşülen miktara eşittir.
- [ ] PB-4 — Kutusuz şubede bir satış stoğu bir kez düşer.
- [ ] PB-5 — Bulut portalından replay dışında yapılan manuel stok hareketinde eksi stok ayarı
  kapalıyken yetersiz stok reddedilir.
- [ ] PB-6 — Dondurulmuş tüketim planı ayarları açıkken, kutusuz şubede satır eklendikten sonra
  reçete değişse de stok, satır eklenirken geçerli olan reçete sürümüyle düşer (BR-7, bugünkü
  davranış).

- [ ] PB-7 — Replay dışında yapılan tedarikçi iadesinde eksi stok ayarı kapalıyken yetersiz stok
  reddedilir.

## Out of scope

- Şube açılışında stok kartlarının hazırlanması (ayrı story, E3).
- Eksi bakiyenin arayüzde ayrıca işaretlenmesi (arayüz `restaurant-web-ui` deposunda, FED) ve
  eksiye düşüşlerin kalıcı, sorgulanabilir bir kaydı. Eksi bakiye stok listesinde eksi sayı olarak
  zaten görünür.
- Kutu ile bulutun farklı yazılım sürümünde çalışmasından doğan tüketim farkı.
- Satınalma siparişi ve tedarikçinin kutuya inmesi (REST-344).
- Bulut portalından yapılan stok işleminin kutuya yönlendirilmesi ayarı
  (`Sync.InventoryCommandRoutingEnabled`).
- Dondurulmuş tüketim planı ayarları kapalıyken reçete sürümü: kutu ve bulut, mutfağa gönderme
  anındaki kendi reçetesiyle düşer; reçete arada değişmişse iki tarafın düştüğü miktar farklı
  olabilir. Ayarlar zorla açılmaz (BR-10).
- Sipariş satırı iptalinin stok etkisi (satışı fireye çevirir, net etkisi sıfırdır).

## Decisions (2026-10-06, Talip)

- Yeni şubede stok kartı yokken eksi stok ayarı kapalıysa kutu satışı reddeder (PB-2); kural
  değişmez. Bunun yerine `KUTU-REHBERI.md` §7.6 kurulum kontrol listesine madde eklenir: kutu
  aktive edilmeden önce açılış sayımı yapılır ya da eksi stok ayarı açılır.
- Replay'de stok yüzünden reddetmeme kuralı yalnız satışa değil, replay edilen bütün stok
  çıkışlarına uygulanır (CB-4a–c): dördünde de kararı kutu verir.
- Eksiye düşüş yalnız uygulama günlüğüne yazılır (CB-5); kalıcı kayıt kapsam dışı.
- CB-6 ve PB-6 dondurulmuş tüketim planı ayarları açıkken geçerlidir; ayarlar kutulu şubeler için
  zorla açılmaz (BR-10). `KUTU-REHBERI.md` §7.6'ya "kutulu şubede iki ayarı aç" maddesi eklenir.
  (Plan aşamasında bulunan spec–kod çelişkisi, 2026-10-06 onaylandı.)
- Replay koruması (`ReplayCatalogGuard`) dondurulmuş plan ayarları açıkken reçete değişikliği yüzünden
  sipariş komutunu reddetmez; bu olmadan CB-6 replay'e hiç ulaşmıyordu (geliştirme sırasında bulundu,
  2026-10-06 onaylandı). Korumanın katalog (fiyat) kısmı kapsam dışı; ayrı hata kaydı (REST-346).
- Stok kartı her değiştiğinde bağlı hammadde tanımının değişiklik zamanı da ilerliyordu (ABP'nin
  ilişki üzerinden ana kaydı güncelleme davranışı). Bulut replay'de stok düşünce tanımın damgası
  ilerliyor, ayarlar kapalıyken koruma sonraki siparişi reddediyordu (CB-8). Koruma artık
  `LastModificationTime`'a değil, tanımın yeni `ConsumptionChangedAt` alanına bakar; bu alanı yalnız
  tüketim hesabını etkileyen değişiklik (birim dönüşümü eklendi, silindi, katsayısı değişti)
  günceller. Ad, açıklama, alerjen değişikliği satışı reddettirmez. ABP davranışına dokunulmaz
  (ABP ayarı seçenekleri birim dönüşümü değişikliğini de görünmez kılıyordu; 2026-10-06 onaylandı).

## Definition of Done

- [ ] `KUTU-REHBERI.md` §7.6 kontrol listesine açılış stoğu ve dondurulmuş plan ayarları maddeleri eklendi

- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale
- [ ] Criterion ↔ evidence table complete for CB-* **and** PB-*
- [ ] Learning pass done (`docs/conventions.md` "Öğrenme turu"): pitfall / ADR added, or "nothing new" stated
- [ ] Spec moved to `specs/done/` (immutable there)
