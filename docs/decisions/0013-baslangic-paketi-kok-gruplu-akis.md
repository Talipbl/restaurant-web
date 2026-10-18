# ADR 0013 — Başlangıç paketi kök grupları akışıdır; kutu bölümü diske indirip partiler hâlinde uygular

- Status: Accepted
- Date: 2026-10-18

## Context

Şube kutusu ilk kurulumda şubenin geçmişini bulutun hazırladığı başlangıç paketinden alır
(`ADR.md`, 2026-09-09: paket materyalize edilir). REST-320 ölçümünde tipik bir şubenin bir yıllık
geçmişi (~55 bin sipariş) 39 dakikada uygulanamadı (`modules/restaurant.sync/BOOTSTRAP-VOLUME.md`).
Sebep paketin boyutu değildi (4,17 MB). Sebep uygulama birimiydi:

- `Orders` bölümü tek atomik grupta, tek transaction'da yazılıyordu. Kutu süreci 1,2 GB belleğe
  çıktı. Süreç durdurulunca bölümün tamamı geri alındı.
- Açık transaction'ın kilitleri durum ucunu ve heartbeat ilerlemesini dondurdu.
- Bölümün bütün chunk'ları bellekte birleşiyor ve tek nesneye çözülüyordu.

Bölümü partilere bölmek için paket biçimi de değişmek zorundaydı. Bugünkü biçim tip başına satır
listesiydi: `Orders` bölümünde siparişler, ödemeler ve sahiplik geçmişi üç ayrı listeydi. Ödemeler
siparişlerden sonra geldiği için bu biçim, bölüm bellekte tutulmadan partilere bölünemez. Parti
boyutu kutunun yerel ayarıdır (spec 0016, R4); bulut partiyi bilemez.

Kısıtlar (spec 0016): bellek sınırı kutu sürecinin tamamını kapsar (D1). Özeti tutmayan bölümden
hiçbir parti yazılmaz (AC-34). Kutu kurulumda yalnız `data/`, `identity/`, `logs/` altına yazabilir.
Sistem üretimde değil; eski paket ve yarım koşu uyumu gerekmez (D7).

## Decision

Bulut her bölümü **kök grupları akışı** olarak üretir: akışın her satırı bir JSON nesnesidir ve bir
kök kaydı, ona yabancı anahtarla bağlı bütün kayıtlarla birlikte taşır (siparişte satırlar, seçili
modifiyeler, ödemeler, sahiplik geçmişi). Paket sözleşme sürümü 2'dir; kutu sürüm 1 paketini
reddeder.

Kutu bölümün chunk'larını `data/bootstrap/<paket>/<bölüm>/<sıra>.chunk` dosyalarına indirir ve
bölümün SHA-256 özetini diskteki dosyalar üzerinden, hiçbir parti yazılmadan önce doğrular. Sonra
akışı satır satır okur ve kendi parti boyutuyla (varsayılan 2.000 kök kayıt) keser. Her parti kendi
transaction'ında yazılır. Bölümün uygulanan kayıt sayısı aynı transaction'da, partinin son yazımı
olarak artar. Kesintiden sonra kutu akışı baştan okur ve bu sayıya ulaşana kadar kök gruplarını
yazmadan atlar.

Atomik grup alanı transaction sınırı değil, bölümlerin uygulama sırasının anahtarı olarak kalır.
Sürekli tanım kanalı eski, tip başına liste biçimini kullanmaya devam eder.

## Consequences

Kazanılan:

- Kutunun belleğinde en fazla bir chunk (4 MB) ve bir parti durur; bellek sipariş sayısıyla büyümez.
- Kesinti en fazla bir partiyi geri alır. Commit edilen partiler kalır.
- Transaction'lar kısa olduğu için durum ucu ve heartbeat aktarım boyunca parti parti ilerler.
- Kök ve bağlı kayıtları aynı partide olduğu için her partiden sonra veritabanı tutarlıdır: bağlı
  kaydı olmayan sipariş ya da siparişi olmayan ödeme yoktur.
- Migration gerekmedi. Devam noktası kontrol noktasının var olan `AppliedRecordCount` alanından türer.

Ödenen:

- Kutu bölümün sıkıştırılmış boyutu kadar disk kullanır (tipik profil ~4 MB). Bölüm uygulanınca
  dizini silinir.
- Bölüm artık bir bütün olarak atomik değildir. Kayıt sayısı bölüm sonunda tutmazsa yazılmış
  partiler kalır; koşu `Failed` olur ve kutu `Ready` olmaz. Yeni paket bu kayıtların üzerine
  kopya üretmeden yazar.
- Sürüm 2 paketini sürüm 1 kutusu okuyamaz. Kutu ile bulut aynı sürümde dağıtılmalıdır.
- Bağlı kaydın köke bağlandığı alanın adı paketten gelir. Kutu bu alanın bağlı tipte var olduğunu,
  tipinin kökün anahtarıyla aynı olduğunu ve EF yabancı anahtarı varsa onun olduğunu denetler;
  bu denetim kiracı/şube izolasyonunun bir parçasıdır.
- Devamda kutu tamamlanmış kök gruplarını ayrıştırarak atlar. Bunun süresi bölüm büyüdükçe artar.

## Alternatives considered

- **Bulut partiyi kessin, her parti ayrı chunk ve ayrı özet olsun.** Parti boyutu kutunun yerel
  ayarı olduğu için bulut partiyi bilemez. Ayrıca parti başına özet AC-34'ü karşılamaz: bozuk
  üçüncü parti fark edildiğinde ilk ikisi yazılmış olur.
- **Biçim aynı kalsın, kutu bölümü bellekte açıp partilere bölsün.** Bellek sınırını (D1) ihlal
  eder; REST-320'de görülen 1,2 GB'ın asıl kaynağı budur.
- **Uygulamayı indirmeyle iç içe yürütmek (chunk geldikçe yazmak).** Özet bölümün sonunda
  doğrulanabildiği için bozuk bölümün ilk partileri yazılmış olurdu (AC-34 ile çelişir).
- **Uygulanan kök sayısı için ayrı bir kolon.** Aynı bilgiyi ikinci kez tutar ve migration ister;
  kayıt toplamı devam noktasını zaten belirler.
- **Satış geçmişini aktivasyondan sonra aktarmak.** Cutover kilidini en çok kısaltan seçenek,
  ama REST-319 K6 kapsam kararını yeniden açar. Bu işin kapsamı değil.

## Revisit triggers

- REST-323 ölçümünde cutover kilidi tipik profilde 30 dakikayı aşarsa: toplu ön okuma ya da geçmişin
  aktivasyondan sonra aktarılması yeniden değerlendirilir.
- Durum ucu aktarım sırasında 2 saniyeyi aşarsa: ilerleme okuması ayrı yalıtımla yapılır.
- Kutu ile bulutun farklı sürümde çalışması gerekirse (kademeli dağıtım): sözleşme sürümü uyumu ele alınır.
- Bir bölümün sıkıştırılmış boyutu kutunun disk bütçesini zorlarsa.
