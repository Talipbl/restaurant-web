# ADR 0010 — Bulut, kutunun stok kararını replay'de geri çevirmez

- Status: Superseded by ADR-0012
- Date: 2026-10-06

## Context

Şube kutusu satışı, üretimi, manuel stok hareketini, transfer gönderimini ve tedarikçi iadesini
kendi veritabanında yapar; bulut aynı komutu sırayla replay eder. Replay bugüne kadar stok
yeterliliğini bulutun bakiyesine göre yeniden kontrol ediyordu. Kutu ile bulutun bakiyesi
ayrışabilir: ayarların kutuya gecikmeli inmesi, bulut portalından kutuya yönlendirilmeden yazılan
stok hareketi, farklı reçete sürümü ya da hata (REST-345). O durumda kutuda fiziksel olarak
gerçekleşmiş bir satış bulutta kalıcı olarak reddediliyordu. Kuyruk sıralı olduğu için reddedilen
komut geçilmiyor, 15 dakikada bir yeniden deneniyor ve ayrışma sürdükçe şubenin bütün senkronu
duruyordu (REST-341).

Aynı sonucu replay koruması da üretiyordu: kutunun satış zamanından sonra kiracıda herhangi bir
reçete, reçete sürümü ya da hammadde tanımı değişmişse sipariş komutu kalıcı reddediliyordu.

## Decision

Bulut, replay sırasında stok yeterliliği yüzünden komutu reddetmez; bakiye eksiye düşer ve
eksik miktar uygulama günlüğüne uyarı olarak yazılır. Kutu, eksi stok ayarına göre kararını işlem
anında verir. Dondurulmuş tüketim planı ayarları açıkken kutu satır eklerken dondurduğu planı komuta
ekler, bulut bu planı kullanır ve replay koruması reçete/hammadde tanımı değişikliği yüzünden
reddetmez.

## Consequences

- Kesintide ayrışan bakiye şubenin senkronunu durdurmaz; sapma eksi bakiye olarak görünür ve
  sayımla düzeltilir.
- Eksi bakiye kalıcı olarak kaydedilmez; yalnız uygulama günlüğünde ve stok listesindeki eksi sayıda
  görünür. Raporlanabilir bir kayıt gerekirse ayrı iş.
- Kutu, eksi stok ayarı kapalıyken stoğu olmayan ürünü satmaz: yeni şubede açılış stoğu girilmeden
  satış yapılamaz (kurulum kontrol listesi, `KUTU-REHBERI.md` §7.6).
- Dondurulmuş plan ayarları kapalıyken reçete değişikliği hâlâ replay'i reddeder; bu kiracılarda
  kesintideki reçete düzenlemesi senkronu durdurmaya devam eder.
- Ayarlar kesinti sırasında açılır ve kutu ayarları henüz almamışsa, kutu plan dondurmaz ve
  eklenti göndermez; koruma ise buluttaki güncel ayara baktığı için reçete değişikliğine rağmen
  komutu kabul eder ve bulut planı kendi güncel reçetesiyle çözer. İki tarafın düştüğü miktar
  sessizce ayrışır (önceden kalıcı retle görünürdü). Önlem: ayarları açtıktan sonra kutuların
  aldığı doğrulanmadan reçete değiştirilmez (`KUTU-REHBERI.md` §7.6).
- Koruma hammadde tanımında `LastModificationTime`'a değil `ConsumptionChangedAt`'a bakar. ABP stok
  kartı her değiştiğinde tanımın değişiklik zamanını da ilerletir; eski hâliyle ayarlar kapalıyken art
  arda iki satıştan ikincisi kalıcı reddediliyordu. Yeni alanı yalnız birim dönüşümü değişikliği
  günceller; tanımın adı ya da açıklaması değişince satış artık reddedilmez.
- Kural "eksiye izin" ile sınırlıdır: şube dondurma, sahiplik, iş günü kontrolleri replay'de de
  uygulanır.

## Alternatives considered

- **Tüketimi yalnız bulutta yapmak** (REST-341'in ilk kararı): kutudaki bakiye satışları görmezdi;
  kutuda yapılan sayım teorik stoğu yanlış okur, ayrışma sessiz kalırdı. REST-329'un geri alınmasını
  gerektirirdi.
- **Replay'de reddetmeye devam etmek:** fiziksel olarak gerçekleşmiş satış buluta hiç giremez ve
  şubenin kuyruğu durur; kurtarma iki veritabanında elle müdahale ister.
- **Dondurulmuş plan ayarlarını kutulu şubeler için zorla açmak:** BR-10'a aykırı ("davranış
  değiştiren zorlama varsayılan kapalı gelir").

## Revisit triggers

- Eksi bakiyenin raporlanması ya da onaylanması gerektiğinde (kalıcı kayıt).
- Replay koruması katalog (fiyat) değişikliği için ele alındığında: aynı kalıcı ret sorunu orada da
  var (ayrı hata kaydı).
- Kutu ile bulutun farklı yazılım sürümünde çalışmasından doğan tüketim farkı sahada görüldüğünde.
