# ADR 0011 — Satınalma siparişinin yazarı gönderimden sonra şubedir

- Status: Accepted
- Date: 2026-10-08

## Context

Mal kabul REST-329'dan beri şube kutusunda çalışır ve siparişin satırına teslim miktarını yazar.
Sipariş ve tedarikçi kutuya ise yalnız başlangıç paketiyle iniyordu. Kutu aktive olduktan sonra
merkezde gönderilen sipariş kutuda yoktu, dolayısıyla şube o sipariş için mal kabul yapamıyordu.
Bootstrap sonrası eklenen tedarikçi de kutuya hiç gelmiyordu.

Sipariş ayrıca iki yazarlıydı: bulut satırları, onayı, gönderimi, kapatmayı ve iptali yazıyor,
kutu teslim miktarını ve tam teslimde kapanışı yazıyordu. Bulut, kutunun henüz buluta ulaşmamış
mal kabulünü görmeden siparişi iptal edebiliyordu. Karar 2026-10-04'te kutu/bulut işlem
matrisinde (K2) verildi.

## Decision

Satınalma siparişinin yazarı durumuna göre belirlenir. Gönderime kadar (hazırlama, satır
düzenleme, onay, gönderim) yazar buluttur. Gönderimden sonra (mal kabul, tam teslimde kapanış,
elle kapatma, iptal) yazar şubedir. Aktif kutulu şubede bulut portalı gönderilmiş siparişi
doğrudan kapatamaz ya da iptal edemez; işlem şube komutu olarak kutuda çalışır.

Gönderilmiş siparişler ve kiracının tedarikçileri tanım kanalıyla kutuya iner. Kutu sipariş
bölümünde yalnız eksik siparişi ekler, mevcut siparişi hiç değiştirmez.

## Consequences

- Kutu aktive olduktan sonra gönderilen siparişe kutuda mal kabul yapılabilir.
- "İptal edilmiş siparişe mal kabul" yarışı tek yazarda çözülür: teslim alınmış mal varsa iptal
  kutuda reddedilir ve ret buluttaki komutun durumunda görünür.
- Kanal siparişte şube yazmalarını ezemez; kutuda kapanmış ama bulutta henüz açık görünen sipariş
  kutuda kapalı kalır.
- Bulut gönderimden sonra siparişi değiştiremez. Yanlış gönderilen sipariş, kutu bağlıyken
  komutla iptal edilir; kutu çevrimdışıysa komut kuyrukta bekler.
- Sipariş kutuya inmeden gelen komut kalıcı reddedilmez, yeniden denenir; kanal 2 dakikada bir
  döndüğü için ilk denemelerden biri başarılı olur.
- Bulutta her mal kabul replay'i siparişi değiştirdiği için kanalın özeti değişir ve tam içerik
  yeniden gönderilir. İçerik sınırlıdır; kabul edildi.

## Alternatives considered

- **Mal kabulü siparişten bağımsızlaştırmak** (siparişsiz mal kabul, siparişle eşleştirme bulutta
  replay sonrası). Mevcut mal kabul akışını ve sipariş fiyatına göre sapma uyarısını bozardı.
- **Kanalın yalnız bulutun yazdığı alanları güncellemesi** (alan bazında birleştirme). Gönderimden
  sonra bulut siparişe yazmadığı için "yalnız ekle" ile aynı sonucu daha karmaşık bir kodla verirdi.

## Revisit triggers

- Gönderimden sonra merkezin siparişi değiştirmesi gereken bir iş ihtiyacı (ör. teslim tarihi
  güncelleme, satır ekleme).
- Kutunun sipariş oluşturması (şubeden doğrudan sipariş).
- Kanal içeriğinin büyüklüğü 512 KiB'lık parça sınırını düzenli olarak aşarsa.
