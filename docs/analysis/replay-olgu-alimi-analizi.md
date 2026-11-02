# Replay: yeniden yargılama mı, olgu alımı mı? — mevcut yapı analizi

> Durum: analiz taslağı (2026-10-08). Karar verilmedi, kod değişmedi.
> Soru: Kutunun buluta gönderdiği komutlar bulutta reddedilip şubenin senkronunu durduruyor.
> Kutu ve bulutun application katmanını ayırmak bunu çözer mi? Çözmüyorsa nerede ve nasıl
> müdahale edilebilir?

## 1. Özet

- Engelin kaynağı ortak application katmanı değil. Kaynak, bulutun kutudan gelen komutu
  **kendi güncel verisiyle yeniden çalıştırması**, sonucu kutununkiyle **alan alan
  karşılaştırması** ve herhangi bir iş kuralı hatasını **kalıcı ret** sayması.
- Kalıcı ret, sıra **şube genelinde** tutulduğu için şubenin bütün kuyruğunu durdurur.
- Kutudaki satış durmaz; outbox yalnız göndermeyi durdurur. Kısıtlanan şeyler bulut
  tarafında birikir: sahiplik bırakılmaz, merkez komutları tamamlanmış sayılmaz, raporlar eksik
  kalır (bkz. §5).
- Proje bu yönde zaten adım atıyor: kimlikler, numaralar, zamanlar ve tüketim planı kutudan
  taşınıyor, eksi stok kararı kutuya bırakılıyor. Eksik olan bunun **ilke** hâline gelmesi.
  Fiyat, vergi, maliyet, modifier, kampanya indirimi ve menü uygunluğu hâlâ bulutta yeniden
  çözülüyor.
- Kod okumasıyla yeni bir bulgu çıktı (§4): ürün maliyeti arka plan işiyle güncellenince katalog
  koruması tetikleniyor. Kesinti sırasında **herhangi bir şubede** yapılan mal kabul, kutunun
  sipariş replay'ini kalıcı reddettirebilir. Henüz testle yeniden üretilmedi.

## 2. Bugünkü hat

```
Kutu: AppService çağrısı ─► SyncCommandInterceptor ─► outbox (SyncCommand, Seq, SourceResult, Attachments)
                                                        │
SyncCommandDispatchService: en küçük Seq'i al ──────────┘  kalıcı ret → DeadLettered → kuyruk durur
                                                            (15 dk'da bir yeniden dener)
Bulut: SyncCommandAppService.SubmitAsync
  1. Zarf doğrulama (alanlar, boyut, OccurredAt ≤ şimdi+5dk)
  2. Kutu kimliği (BranchBox, credential, kiracı/şube eşleşmesi)
  3. Payload hash, zarf hash
  4. ApplyAsync (Serializable tx)
     a. Inbox: tekrar/çakışma; şube genelinde sıra (PreviousCommittedSeq, önceki uygulanmamışsa Blocked)
     b. Registry.Resolve (desteklenen komut)
     c. AuthenticateActorAsync (kullanıcı bugün aktif mi, şubede mi, terminal kutuya bağlı mı)
     d. ReplayCatalogGuard (yalnız Order)
     e. Registry.ExecuteAsync → gerçek AppService (yetki politikası + ABP interceptor'ları + domain)
     f. ValidateResult (bulut sonucu ↔ kutu SourceResult)
     g. ReleaseOwnershipAsync, BranchCommand tamamlama
  5. Herhangi bir BusinessException / yetki / JSON / beklenmeyen hata → RecordFailureAsync → kalıcı ret
```

Kaynak: `Restaurant.Sync.Application/Services/SyncCommandAppService.cs`,
`Replay/SyncReplayRegistry.cs`, `Replay/ReplayCatalogGuard.cs`,
`Restaurant.Sync.BranchBox/Outbox/SyncCommandDispatchService.cs`.

Replay edilen 36 komut: sipariş (16), iş günü (2), kasa (3), envanter (15: mal kabul, sayım,
üretim, iade, transfer, stok hareketi, PO kapatma/iptal).

## 3. Ret noktaları envanteri

"Fiilen olmuş işi reddeder mi?" sütunu şunu soruyor: kutu bu işi kesintide gerçekten yaptıysa
(müşteri ödedi, mal geldi), bulut yine de reddedebilir mi?

| # | Nokta | Kontrol | Ret | Fiilen olmuş işi reddeder mi? | Öneri |
|---|---|---|---|---|---|
| R1 | Zarf doğrulama | Alanlar, boyut, gelecek zaman | Kalıcı | Hayır (bozuk veri) | **Kalsın** |
| R2 | Kutu kimliği | Revoked, credential, kiracı/şube | Kalıcı | Hayır (güvenlik) | **Kalsın** |
| R3 | Hash'ler, zarf çakışması | Bütünlük | Kalıcı | Hayır | **Kalsın** |
| R4 | Desteklenmeyen komut | Registry | Kalıcı | Sürüm farkında **evet** (yeni kutu, eski bulut) | Geçici yap: bulut güncellenince akar |
| R5 | Şube geneli sıra | `PreviousCommittedSeq`, önceki uygulanmamış | Geçici / Blocked | Doğrudan değil; **başka bir komutun reddini bütün şubeye yayar** | Aggregate bazında izolasyon (§6-B) |
| R6 | Aktör doğrulama | Kullanıcı **bugün** aktif, şubede; terminal etkin | Kalıcı | **Evet**: kesinti sırasında işten çıkarılan/pasifleştirilen garsonun satışı | O anki yetkiye bak; şimdiki durum yalnız işaret |
| R7 | Yetki politikası | `[Authorize]` politikası replay'de yeniden değerlendirilir | Kalıcı | **Evet**: rol/izin kesintide değiştiyse | R6 ile aynı |
| R8 | Katalog koruması (katalog) | Kiracıda herhangi bir katalog satırı `CatalogVersion`'dan sonra değişti mi | Kalıcı | **Evet**, kiracı genelinde (REST-346) ve §4'teki maliyet işi nedeniyle insan müdahalesi olmadan da | Kaldır; fiyat vb. kutudan taşınınca anlamsızlaşır |
| R9 | Katalog koruması (reçete) | Donmuş plan ayarları kapalıyken | Kalıcı | Evet | REST-341 ile ayar açıkken zaten atlanıyor; ayar kalıcı açık olunca kaldır |
| R10 | Domain guard'ları (AddLine) | Ürün şubede satışta mı, aktif mi, aktif menüde mi | Kalıcı | **Evet**: merkez kesintide ürünü pasifleştirirse | Replay'de atla (kutu satış anında kontrol etti) |
| R11 | Domain guard'ları (gün, kasa, stok dondurma) | `EnsureDayOpen`, `EnsureCashSessionOpen`, `IsStockFrozen` | Kalıcı | Normalde hayır: aynı kuyruktaki önceki komutlar durumu kurar | Kalsın; sıra korunduğu sürece tutarlı |
| R12 | Sonuç karşılaştırması | Toplam, vergi, satır fiyat/maliyet/indirim/modifier, ödeme alanları… | Kalıcı | **Evet**: katalog farkı, kod sürümü farkı, deterministik olmayan kimlik | Ret değil, **fark kaydı** (§6-D) |
| R13 | Beklenmeyen istisna, `DbUpdateException` | — | Kalıcı | Belirsiz (bulut hatası da olabilir) | **Geçici** yap; N denemeden sonra işaretle |

Özet: R1–R3 gerçek reddir ve kalmalı. R6–R10 ve R12, kutunun **fiilen verdiği bir kararı**
bulutun bugünkü verisiyle yeniden yargılıyor. R5 ise bu retleri bütün şubeye yayıyor.

## 4. Yeni bulgu: maliyet güncellemesi katalog korumasını tetikliyor

> **Durum: kod okumasıyla çıkarım, testle yeniden üretilmedi.**

- `ReplayCatalogGuard`, `ProductOrganizationUnit` için `LastModificationTime > CatalogVersion`
  kontrolü yapıyor, **kiracı genelinde**.
- `ProductOrganizationUnit.Cost`, `RecalculateRecipeCostsJob` → `RecipeAppService.UpdateProductCostFromRecipeInternalAsync`
  → `ProductManager.UpdateProductCostForOrganizationUnitAsync` yoluyla güncelleniyor.
- Bu iş mal kabul, iade, üretim, transfer ve manuel malzeme düzenlemesinde kuyruğa giriyor.

Sonuç olarak kesinti sırasında herhangi bir şubede maliyeti değiştiren bir mal kabul yapılırsa,
o şubenin `ProductOrganizationUnit` satırı ilerliyor ve offline şubenin sipariş replay'leri
`CatalogMismatch` ile kalıcı reddediliyor. Kimsenin katalogla oynamasına gerek yok. Kutunun
**kendi** mal kabul replay'i de bulutta bu işi tetikleyebilir. Bu durumda aynı kuyrukta ondan
sonra gelen eski sürümlü siparişler kendi kendini bloklar.

Ayrıca `unitCost` R12'de karşılaştırılıyor. Satırın maliyeti bulutta güncel `Cost`'tan
okunduğu için, koruma geçse bile maliyet farkı `ResultMismatch` üretir.

REST-346'ya eklenmeli: yeniden üretim testine "başka şubede mal kabul" senaryosu da girmeli.

## 5. "Kutu bloke oluyor": tam olarak ne kısıtlanıyor?

Kutunun POS'u outbox durduğu için satış yapmayı bırakmaz. Kuyruk durunca etkilenenler:

| Etki | Neden |
|---|---|
| Sipariş / kasa / iş günü sahipliği bulutta şubede kalır | `ReleaseOwnershipAsync` yalnız başarılı `CloseOrder`/`CancelOrder`/`CloseCashSession`/`CloseBusinessDay` replay'inde çalışır |
| Merkezden gönderilen şube komutları (K→B) tamamlanmış görünmez | `CausationCommandId` ile tamamlama replay başarısına bağlı |
| Bulut raporları, konsolide stok, ciro eksik kalır | Veri buluta ulaşmaz |
| Mutabakat elle yapılır, dead-letter 15 dakikada bir aynı sebeple düşer | Kalıcı ret + sıralı kuyruk |
| Sürüm güncellemesi ve geçiş (cutover) riskli hâle gelir | Boşalmamış outbox ile kutu değiştirmek veri kaybı riski taşır |

Yani asıl maliyet şube operasyonu değil, **merkezin şubeyi görememesi ve şube adına
yazamaması**. Kuyruk ne kadar uzun durursa mutabakat o kadar pahalı olur.

## 6. Müdahale noktaları

### A. Ana tasarım seçimi: alım yolu nasıl olmalı?

**Seçenek 1 — "Kutu kararı" modu (mevcut replay'i genişletmek).**
Replay aynı AppService'leri çalıştırmaya devam eder. Kutunun fiilen verdiği kararlar (fiyat,
vergi, maliyet, modifier, kampanya indirimi, menü/ürün uygunluğu) bulutta yeniden çözülmez,
`SourceResult`/`Attachments`'tan okunur. Bu, `InventoryManager.IsReplayingBranchDecision` ve
donmuş tüketim planının (REST-341) genelleştirilmiş hâlidir.

- Artı: küçük adımlarla ilerler, domain invariant'ları (durum makinesi, toplam hesabı) çalışmaya
  devam eder, mevcut test altyapısı (gerçek outbox zarfı) korunur.
- Eksi: domain'deki `ReplayContext` dalları artar (bugün yaklaşık 50 yerde). Bunu dağınık `if`
  yerine tek bir politika noktası (ör. `IBranchDecisionSource`: "fiyatı kim verir?") toplamalı.

**Seçenek 2 — Ayrı alım yolu (olgu/durum yazımı).**
Bulut AppService çalıştırmaz; kutunun ürettiği aggregate durumunu (sipariş + satırlar + ödemeler)
doğrudan yazar. Yan etkileri (stok tüketimi, sahiplik, olaylar) alım servisi tetikler.

- Artı: kod sürümü farkı ve katalog farkı tamamen ortadan kalkar, bulut tarafı sade olur.
- Eksi: `SourceResult` bugün DTO, tam aggregate durumu değil. Domain invariant'ları atlanır.
  Yan etkilerin (stok, maliyet, olay) ikinci bir kopyası yazılır: kullanıcının önerdiği "ayrı
  katman"ın bulut tarafındaki karşılığı bu, ve ikinci kopya da zamanla kayar. 36 komut için
  büyük iş.

**Öneri:** Seçenek 1. Fiyatlandırma ve tüketim gibi kararlar zaten kutuda veriliyor ve taşınıyor.
Bunları tek politika noktasında toplamak, ayrı bir alım katmanından daha az kod ve daha az
kayma riski demek. Seçenek 2'yi yalnız sipariş dışındaki bir alan Seçenek 1'e sığmazsa
düşünmek gerekir.

### B. Kuyruk izolasyonu (R5)

Bugün sıra iki tarafta da şube geneli:
- Kutu: `ClaimNextAsync` en küçük gönderilmemiş `Seq`'i alıyor; dead-letter varsa duruyor.
- Bulut: `last != null && !last.Applied → ReplayBlocked`, `PreviousCommittedSeq` zinciri.

Aggregate bazında izolasyonda yalnız aynı `AggregateId`'nin sonraki komutları bekler. Zorluk
bağımlılıklarda:
- `AddPayment` → kasa oturumu (`OpenCashSession`).
- `CloseBusinessDay` → o günün bütün siparişleri ve kasaları.
- Transfer gönder/al → stok.

Bu yüzden basit "aggregate'e göre böl" yetmez. Bağımlı aggregate'leri sayan bir model gerekir
(ör. `CloseBusinessDay`, o günün karantinadaki siparişi varsa bekler). Seçenek 1 uygulanınca R5
nadiren tetikleneceği için bu adım **ertelenebilir**.

### C. Katalog koruması (R8, R9)

Fiyat, vergi, maliyet, modifier ve kampanya kutudan taşındığında korumanın koruduğu bir şey
kalmaz. Doğru sıra şöyle:
1. REST-346'nın yeniden üretim testine §4 senaryosunu ekle.
2. Seçenek 1 ile satır değerlerini taşı.
3. Korumayı kaldır.

Ara çözüm olarak "kontrolü komutun ürünlerine daralt" yalnız R8'in kiracı geneli kısmını çözer.
§4'teki maliyet işi siparişteki ürünü de değiştirebildiği için ara çözüm onu kapatmaz.

### D. Sonuç karşılaştırması (R12)

Seçenek 1'de bulut aynı değerleri kutudan aldığı için karşılaştırma çoğunlukla eşit çıkar.
Kalan farklar (kod sürümü, hesap düzeltmesi) **ret değil kayıt** olmalı: komut uygulanır, fark
`SyncException` benzeri bir kayıtta "mutabakat gerekli" olarak işaretlenir. `SyncException`
varlığı zaten var; şu an yalnız başarısız komutlar için açılıyor.

Kalıcı ret yalnız yapısal farklarda kalmalı (satır sayısı farklı, kimlik eşleşmiyor), çünkü
bunlar sonraki komutların satır eşlemesini (`LineIdMap`) bozar.

### E. Aktör ve yetki (R6, R7)

Kutu, işlem anında kullanıcıyı ve yetkisini yerel kopyayla doğruladı. Kesintide yapılan
değişiklik (pasifleştirme, rol kaldırma) bu kararı geriye dönük geçersiz kılmamalı. Yine de
öneri olarak:
- Kullanıcı kiracıda ve şubede **var** olmalı (sahte kimliğe karşı); yoksa kalıcı ret.
- Bugün pasif ya da yetkisizse uygula ve işaretle.

Güvenlik açısından: kutu kimliği (R2) doğrulandığı için aktör bilgisi kutunun beyanıdır. Bu, ÖKC
ve revoke kararlarıyla (kutu vardiya sonuna kadar otoritedir) tutarlıdır.

### F. Hata sınıflaması (R4, R13)

`SubmitAsync`'teki catch blokları her şeyi kalıcı sayıyor. Üç sınıf olmalı:

| Sınıf | Örnek | Davranış |
|---|---|---|
| Reddet | R1–R3, yapısal sonuç farkı, var olmayan aktör | Kalıcı, dead-letter |
| Kabul et ve işaretle | İş kuralı çatışması, değer farkı, bugün pasif kullanıcı | Uygulanır + `SyncException` |
| Tekrar dene | Desteklenmeyen komut (sürüm), beklenmeyen istisna, DB hatası | Geçici, geri çekilmeli |

## 7. Kullanıcının önerisi: application katmanını ayırmak

| Ayrım | Değerlendirme |
|---|---|
| Kutuya ayrı AppService'ler, domain ortak | Engeli çözmez: bulut yine yeniden yargılar. Orkestrasyon kopyalanır. Yalnız akışı gerçekten farklı işler için anlamlı (PIN girişi, manuel kart tutarı, PO'suz mal kabul) |
| Bulutta ayrı alım katmanı | §6-A Seçenek 2. Mümkün ama yan etkilerin ikinci kopyası doğar |
| Domain'i de ayırmak | Önerilmez: iki hesaplama motoru kaçınılmaz olarak birbirinden uzaklaşır |

Asıl kaldıraç katmanları ayırmak değil, **karar sahipliği**: kutunun verdiği karar buluta
sonuç olarak gelir, bulut onu yeniden hesaplamaz.

## 8. Önerilen sıra

1. **§4'ü testle yeniden üret**, REST-346'ya ekle. Hızlı ve en yüksek getirili adım.
2. **Hata sınıflaması (§6-F)**: R13 ve R4'ü geçici yap. Küçük ve bağımsız bir değişiklik.
3. **Kutu kararı politika noktası (§6-A, Seçenek 1)**: önce `AddLine` (fiyat, vergi, maliyet,
   modifier, menü/ürün guard'ları), sonra kampanya indirimi.
4. **Katalog korumasını kaldır (§6-C)**, sonuç karşılaştırmasını kayda çevir (§6-D).
5. **Aktör kuralını gevşet (§6-E)**.
6. Gerekirse **aggregate bazında kuyruk (§6-B)**.

## 9. Karar gerektiren noktalar

- **D1**: Alım modeli: Seçenek 1 (kutu kararı modu) mı, Seçenek 2 (ayrı alım yolu) mu?
- **D2**: Değer farkında "kabul et ve işaretle" kabul ediliyor mu? Bu, bulutun kutu tutarını
  doğru kabul etmesi demek. Mutabakatı kim, hangi ekranda yapar?
- **D3**: Kesintide pasifleştirilen kullanıcı ya da ürün için satış uygulansın ve işaretlensin
  mi?
- **D4**: Aggregate bazında kuyruk şimdi mi, sonra mı?
