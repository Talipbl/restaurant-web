# Şube kutusu başlangıç aktarımı — hacim ölçümü (REST-320 Faz 3)

Ölçüm tarihi: **12 Eylül 2026** · Ortam: tek makine (Windows 11, SQL Server 2022, bulut + kutu
aynı host'ta, ağ gecikmesi yok) · Kod: `REST-320` dalı.

> Ölçüm **kopya veritabanlarında** yapıldı (`RestaurantWeb_REST320`, temiz kurulan
> `RestaurantBox_Clean`); dev veritabanlarına dokunulmadı. Veri, `etc/volume-seed/seed-branch-volume.sql`
> ile mevcut kapalı siparişlerin geçmişe yayılarak çoğaltılmasıyla üretildi — satır/sipariş,
> modifiye/satır ve ödeme/sipariş oranları dev verisinin oranlarıdır.

## Sonuç: bir yıllık geçmiş bu tasarımla kutuya aktarılamıyor

Tipik bir şube hacminde (12 ay, ~150 sipariş/gün) aktarım **39 dakikada tamamlanamadı** ve
ölçüm orada kesildi. Sorun paket boyutu değil — paket yalnızca 4,17 MB. Sorun, **`Orders`
bölümünün tek bir atomik transaction'da uygulanması**: süreç 1,2 GB belleğe çıktı, hiçbir sipariş
commit edilmedi ve süreç durdurulduğunda o bölümün tamamı geri alındı.

Bu hâliyle cutover kilidi (şubenin satış yapamadığı süre) bir saati aşar ve sonu belirsizdir.

## Ölçülen değerler — tipik profil

Kaynak veri: **55.223 sipariş**, 88.332 satır, 14.490 modifiye seçimi, 62.102 ödeme
(12 aya yayılmış; üretimi 45 sn sürdü).

| Aşama | Süre | Not |
| --- | --- | --- |
| Paket hazırlama (`prepare`) | **15,5 sn** | Cutover kilidi burada konuyor |
| Kutu şeması (migration'lar, boş veritabanı) | 20 sn | Kurulum başına bir kez |
| İndirme + uygulama | **> 39 dk, tamamlanmadı** | 17/23 bölüm; `Orders` bitmedi |
| **Cutover kilidi toplam** | **> 40 dk** | Kilit `prepare`'de konup **aktivasyonda** kalkıyor |

Paket: **23 bölüm, 48.696 kayıt, 4,17 MB sıkıştırılmış**.

| Bölüm | Kayıt | Sıkıştırılmış | Chunk |
| --- | ---: | ---: | ---: |
| Orders | 48.291 | 4.224 KB | 2 |
| StockTransactions | 205 | 14,9 KB | 1 |
| Catalog | 58 | 6,1 KB | 1 |
| StockDocuments | 14 | 3,2 KB | 1 |
| StockBalances | 22 | 2,5 KB | 1 |
| Diğer 18 bölüm | 106 | < 2,3 KB | 1 |

Paketin **%99'u tek bölümde**: `Orders`. Ölçekle ilgili her karar bu bölümle ilgilidir.

### Kaynak tüketimi (kutu süreci)

| Ölçü | Değer |
| --- | --- |
| Working set (tepe) | **1,21 GB** |
| Working set (sürekli) | ~1,05 GB |
| CPU (39 dk boyunca) | 2.442 sn — yani ~1 çekirdek sürekli dolu |
| Kutu veritabanı | 16 MB (boş şema) → 80 MB (çoğu transaction log) |

Pilot donanımının (bkz. `project_pilot_hardware_beko_x30`) bu profili kaldırması şüpheli:
1,2 GB yalnızca aktarım için, üstelik sipariş sayısı iki katına çıkarsa bu değer de büyüyor.

## Bulgular

1. **`Orders` tek atomik grupta uygulanıyor.** `BootstrapImportService.ApplyAtomicGroupAsync`
   bölüm grubunu tek transaction'da yazıyor; 48 bin kayıt için bu, dakikalarca süren tek bir
   transaction demek. Kesinti hâlinde checkpoint yok: süreç durdurulduğunda 39 dakikalık iş
   tamamen geri alındı (uygulanan bölüm sayısı 17'den 16'ya düştü).
2. **Kutunun durum uç noktası aktarım sırasında cevap vermiyor.** `/api/branchbox/status`
   ilerlemeyi `Sync_BootstrapRuns` / `Order_Orders` üzerinden okuyor; açık transaction'ın
   kilitleri yüzünden istek asılı kalıyor. FED-182'nin "kurulum ekranı ilerlemeyi gösterir"
   kriteri bu hâliyle **karşılanamaz** — ekran tam da en çok ihtiyaç duyulan anda boş kalır.
   Aynı sebeple bulut heartbeat telemetrisi de bu süre boyunca ilerlemiyor.
3. **Chunk'lama ölçeği taşımıyor.** 4,2 MB'lık `Orders` bölümü 2 chunk; kesintiden devam etme
   birimi de bu. Yarım kalan bir chunk'ın uygulanması baştan başlıyor.
4. **Paket boyutu sorun değil.** 4,17 MB'lık bir paketi şube internetinden indirmek saniyeler
   sürer; darboğaz tamamen kutudaki yazma tarafında.

## Öneriler (uygulanmadı — ayrı iş kalemi)

* `Orders` bölümünü **parçalı uygula**: sabit boyutlu gruplar (ör. 2.000 sipariş) hâlinde
  transaction aç/kapat ve her grubu checkpoint'le. Böylece hem bellek sabitlenir hem kesintiden
  devam gerçek anlam kazanır.
* İlerleme okumasını uzun transaction'dan ayır: durum uç noktası `READ UNCOMMITTED` ile okusun
  ya da ilerleme ayrı bir bağlantıda tutulsun.
* Cutover kilidi süresini kısaltmak için **satış geçmişini aktivasyondan sonra** aktarmayı
  değerlendir: kutu satışa `Ready` olduğu anda açılır, geçmiş arka planda dolar. Bu bir kapsam
  kararıdır (REST-319 K6'nın yeniden ele alınması).

## Kabul edilebilir azami cutover kilidi

Ölçüm bu hedefi **veremedi**: tipik profilde aktarım tamamlanmadığı için üst sınır bilinmiyor.
Yukarıdaki parçalı uygulama yapıldıktan sonra ölçüm tekrarlanmalı. Hedef olarak önerilen sınır —
şubenin bir kapanış–açılış arasında geçişi tamamlayabilmesi için — **30 dakikadır**; mevcut
tasarım bunu tipik profilde aşıyor.

## Ölçülmeyenler

* **Yüksek hacim profili** (~600 sipariş/gün, ~220 bin sipariş): tipik profil tamamlanmadığı için
  koşulmadı.
* Gerçek şube ağı üzerinden indirme süresi (ölçüm tek makinede yapıldı).
* Bir yıllık geçmişin kutuda **sorgulanma** performansı (salt okunur geçmiş ekranları).
