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

---

# REST-323 — partili uygulamadan sonra ölçüm

Bu bölüm REST-323'ün (spec 0016) ölçüm düzenini yazar. Sonuçlar ölçüm yapıldıktan sonra aşağıdaki
"Sonuçlar" başlığına REST-320 tablolarıyla aynı düzende eklenir.

## Ölçüm düzeni

- **Ortam:** tek makine, SQL Server, bulut ve kutu aynı host'ta. Kutu Release derlemesinden çalışır
  (`apps/Restaurant.BranchBox/bin/Release/net10.0/Restaurant.BranchBox.exe`). Parti boyutu ayarı
  verilmez; varsayılan 2.000 kök kayıt kullanılır.
- **Veritabanları:** geliştirme bulut veritabanının `COPY_ONLY` yedeğinden iki kopya:
  `RestaurantWeb_REST323_Tipik` ve `RestaurantWeb_REST323_Yuksek`. Kutu her koşuda temiz bir
  veritabanıyla başlar (`RestaurantBox_REST323_TipikA`, `RestaurantBox_REST323_TipikB`, yüksek profil
  için `RestaurantBox_REST323_YuksekA`). Geliştirme veritabanlarına dokunulmaz.
- **Hacim:** `etc/volume-seed/seed-branch-volume.sql`. Tipik profil `TargetOrderCount=54750`
  (12 ay, ~150 sipariş/gün), yüksek profil `TargetOrderCount=219000` (~600 sipariş/gün).
- **Koşular:**
  - **Tipik A (kesintisiz):** hazırlama → kutu `Ready` → aktivasyon. Aktivasyondan sonra
    `etc/volume-seed/check-identity-after-bootstrap.sql` kutu veritabanında çalışır.
  - **Tipik B (kesintili):** bulut kopyası hazırlama sonrası yedeğinden geri yüklenir; kutu aynı paketi
    alır. Günlükte `Orders` bölümünün en az iki parti satırı görülünce kutu süreci
    `Stop-Process -Force` ile öldürülür ve yeniden başlatılır. Koşu bitince iki kutu veritabanının
    bütün tablolarının satır sayıları karşılaştırılır.
  - **Yüksek A:** tipik A'nın yüksek profil karşılığı. Kesintili koşu yapılmaz.
- **Örnekleyici:** `etc/volume-seed/measure-bootstrap.ps1` (PowerShell 7). Tek bir CSV dosyasına
  dört tür satır yazar. Zamanlar UTC'dir:

  | `Kind` | Aralık | Kaynak | Kolonlar |
  | --- | --- | --- | --- |
  | `process` | 2 sn | Kutu süreci, adıyla her örnekte yeniden bulunur | `ProcessId`, `WorkingSetMB`, `PrivateMB`, `CpuSeconds`, `CpuPercent` |
  | `status` | 10 sn | `GET /api/branchbox/status` | `StatusMs`, `HttpStatus`, `Error` |
  | `heartbeat` | 5 sn | Bulutta `Devices_BranchBoxes.LastSeenAt` | `BoxId`, `LastSeenAt` |
  | `progress` | 5 sn | Bulutta `Devices_BranchBoxes.BootstrapRun*` | `RunStatus`, `AppliedSectionCount`, `AppliedRecordCount`, `CurrentSection`, `LastAppliedAt` |

  Örnekleyiciler ayrı iş parçacıklarında koşar; asılı kalan bir durum isteği bellek örneklerini
  geciktirmez. Bu yüzden satırlar dosyada zaman sırasıyla değil, örnek bitince yazılır; çözümlemede
  `TimestampUtc`'ye göre sıralanır. Süreç öldürülüp yeniden başlatılınca `ProcessId` değişir;
  süreç yokken `process` satırı `process-not-found` hatasıyla yazılır.

  ```powershell
  pwsh -File etc/volume-seed/measure-bootstrap.ps1 -OutputDirectory artifacts/rest323/tipikA `
       -CloudDatabase RestaurantWeb_REST323_Tipik -BoxId <kutu kimliği>
  ```

  `-DurationSeconds` verilmezse örnekleyici Ctrl+C'ye kadar çalışır. Çıktılar `artifacts/rest323/`
  altına yazılır ve depoya girmez.
- **Parti süreleri:** kutu günlüğündeki parti satırlarından (`LoggingBootstrapPartitionListener`,
  Information düzeyi) okunur: bölüm, parti sırası, kök sayısı, kayıt sayısı, süre.

## Ölçülecekler ve kabul eşikleri

| Ölçü | Kaynak | Eşik (spec 0016) |
| --- | --- | --- |
| Koşu sonucu | Kutuda `Sync_BootstrapRuns.Status` | `Completed` (AC-1, AC-2) |
| Cutover kilidi toplamı | Hazırlamanın başı → aktivasyon | 30 dk raporlanır, kabul kapısı değil (AC-4) |
| Durum ucu yanıt süresi | `status` satırları | Aktarım boyunca her yanıt ≤ 2.000 ms (AC-25) |
| Heartbeat aralığı | `heartbeat` satırlarında `LastSeenAt` değişimleri | En büyük fark ≤ heartbeat aralığının 2 katı (AC-27) |
| İlerleme | `progress` satırları | `Orders` bitmeden `AppliedRecordCount` en az bir kez artar (AC-28) |
| Bellek | `process` satırları | Tepe ve sürekli değer raporlanır (AC-29); yüksek/tipik tepe oranı ≤ 1,25 (AC-30) |
| Kesintili koşu | Tipik A ve B tablo satır sayıları | Paketin yazdığı tablolarda fark yok (AC-20) |
| Kimlik sayacı | `check-identity-after-bootstrap.sql` | `SONUÇ: GEÇTİ` (AC-35) |

## Sonuçlar

Henüz ölçülmedi (plan 0016, adım 11–12).
