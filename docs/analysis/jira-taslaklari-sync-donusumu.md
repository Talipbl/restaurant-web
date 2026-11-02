# Jira taslakları — senkron dönüşümü (ADR 0012)

> **Durum: Jira'ya yazıldı (2026-10-08).** J1 ve J2 öneriyle onaylandı. Kanonik metin artık
> Jira'dadır; bu dosya tarihsel kayıttır.
>
> | Taslak | Jira |
> |---|---|
> | T0 epic | REST-347 |
> | T1 F0a | REST-348 |
> | T2 F0b | REST-346 (güncellendi) |
> | T3–T10 F1–F8 | REST-349 … REST-356 |
> | T11 | REST-304 (senkron bölümü güncellendi) |
> | T12 | REST-300 (yeniden yazıldı, başlık "mutabakat kuyruğu") |
>
> E3 taraması: REST-313 (kapsam "satış + salt okunur geçmiş" ve tamamlanma ölçütü ADR 0012'ye
> göre) ve REST-342 (eskimiş "stok yalnız bulutta düşer" satırı) güncellendi. İncelemedeki
> REST-295, REST-298, REST-299, REST-305, REST-324 ve geçiş için gerekli REST-343'e ADR 0012
> etkisini anlatan yorum eklendi; açıklamaları değişmedi. Hiçbir kayıt kapatılmadı.
> Kaynak: `docs/decisions/0012-senkron-olgu-outbox-toleransli-okuma.md`, `docs/analysis/sync-donusum-plani.md`.
> Mevcut kayıtlar 2026-10-08'de Jira'dan okundu: REST-313 altındaki 15 kayıt ve REST/FED'de
> "replay / outbox / senkron" geçen 38 açık kayıt.

## Karar gerektiren iki nokta

**J1 — Kayıtlar nereye bağlanır?**
Öneri: **yeni bir epic** (`[E7] Senkron dönüşümü`) açılır ve REST-313 (E3) ile "relates to"
ilişkisiyle bağlanır. Jira'da epic başka bir epic'in altına giremez. Dokuz story'yi E3'e doğrudan
eklemek de mümkün, ama E3'te zaten 14 açık ya da incelemede kayıt var ve dönüşümün kendi bitiş
ölçütü (F8: replay kodunun silinmesi) E3'ün bitiş ölçütünden ayrı.

**J2 — F2–F8 ne kadar ayrıntılı yazılır?**
Öneri: F0 ve F1 kabul kriterleriyle **tam**. F2–F4 amaç, kapsam sınırı ve bitti ölçütüyle
**kaba**. F5–F8 yalnız amaç ve bağımlılık. Her fazın kabul kriterleri faz başlarken o fazın
spec'inden (`/analyze`) Jira'ya eklenir. Gerekçe: F5–F8'in ayrıntısı F2–F4'ten öğrenilecek; bugün
yazılan kriterler o zamana kadar eskir.

## İşlem özeti

| Taslak | İşlem | Tür | Üst kayıt |
|---|---|---|---|
| T0 | Yeni kayıt | Epic | — |
| T1 — F0a | Yeni kayıt | Bug | T0 |
| T2 — F0b | **REST-346'nın açıklaması güncellenir** | Bug (mevcut) | REST-313 (değişmez) |
| T3 — F1 | Yeni kayıt | Story | T0 |
| T4 — F2 | Yeni kayıt | Story | T0 |
| T5 — F3 | Yeni kayıt | Story | T0 |
| T6 — F4 | Yeni kayıt | Story | T0 |
| T7 — F5 | Yeni kayıt | Story | T0 |
| T8 — F6 | Yeni kayıt | Story | T0 |
| T9 — F7 | Yeni kayıt | Story | T0 |
| T10 — F8 | Yeni kayıt | Story | T0 |
| T11 | **REST-304'ün "Senkron ve şema uyumluluğu" bölümü güncellenir** | Story (mevcut) | REST-316 (değişmez) |
| T12 | **REST-300'ün açıklaması yeniden yazılır** | Story (mevcut) | REST-313 (değişmez) |

Etiketler (yeni kayıtların hepsi): `branchbox`, `offline-sync`, `sync-v2`.

### Bağlantılar

| Kaynak | İlişki | Hedef | Gerekçe |
|---|---|---|---|
| T0 | relates to | REST-313 | E3'ün senkron kısmının yeni modeli |
| T4 (F2) | blocks | T5 (F3) | Kutu yakalaması zarfı ve varsayılan işaretini kullanır |
| T5 (F3) | blocks | T6 (F4) | Projektör, yakalanan satır biçimini okur |
| T6 (F4) | blocks | T7, T8, T9 | Aggregate taşımaları alım altyapısına bağlı |
| T7 (F5) | blocks | T8 (F6) | İş günü kapanışı o günün sipariş akışlarının yansıtılmasını bekler |
| T7, T8, T9 | blocks | T10 (F8) | Söküm, bütün aggregate'ler taşınınca yapılır |
| T6 (F4) | blocks | REST-300 | Mutabakat kuyruğu F4'ün ürettiği işaretleri gösterir |
| T3 (F1) | relates to | REST-304 | Protokol aralığı iki kayıtta da geçiyor; uygulama T3'te |
| T3 (F1) | relates to | REST-330 | Atlanan veri sayısı kanal sağlığında raporlanır |
| T5 (F3) | relates to | REST-306 | Uçtan uca eşitlik testi, ayrışma test paketinin bir parçası |
| T10 (F8) | relates to | REST-299, REST-343 | Söküm, bu kayıtların yazdığı replay kodunu kaldırır |

### Değişmeyen kayıtlar

- **REST-341, REST-344, REST-345:** sürüyorlar; geçiş döneminde replay üzerinde çalışmaları doğru.
- **REST-343** (ödeme `paidAt` uyuşmazlığı): geçiş döneminde ödemeler replay'den geçtiği için
  gerekli. F5 sonrası anlamsızlaşır; T10 ile ilişkilendirilir, kapatılmaz.
- **REST-298, REST-299** (outbox, replay uç noktası; incelemede): değişmez. Tarihsel kayıt.
- **REST-327, REST-328, REST-330, REST-331** (REST-324 alt görevleri): değişmez.

### Dikkat: FED-181

FED-181 ("Senkron istisna kuyruğu ve yönetici çözümleme ekranı (React)") **In Progress** durumunda
ve REST-300'e bağlı. T12, REST-300'ün kapsamını değiştiriyor. **Öneri:** FED-181'i yürüten kişiye
T12 onaylanmadan önce haber verilsin. Ekranın veri modeli (komut yerine işaretlenmiş durum ve
bekletilen akış) değişecek; bugün yazılan bileşenlerin bir kısmı boşa gidebilir.

---

## T0 — Epic

**Başlık:** [E7] Senkron dönüşümü: olay tabanlı yukarı kanal, toleranslı aşağı kanal

### Açıklama

#### Amaç

Kutuda fiilen gerçekleşmiş bir işin bulutta iş kuralı yüzünden reddedilmesini ve tek bir retle
şubenin bütün senkronunun durmasını ortadan kaldırmak. Bulut güncellemesinin eski kutuların aşağı
kanalını durdurmasını engellemek.

#### Karar

ADR 0012 (`docs/decisions/0012-senkron-olgu-outbox-toleransli-okuma.md`):

- Kutu, aggregate'in son durumunu iş işlemiyle aynı transaction içinde outbox'a yazar.
- Bulut bu durumu yeniden hesaplamadan yansıtır.
- Kalıcı ret yalnız zarf, kutu kimliği ve bütünlük hatalarında var. İş kuralı açısından tutarsız
  durum uygulanır ve mutabakat kaydı olarak işaretlenir.
- Eksik alanın varsayılanı entity'nin model creation'ında tanımlanır.
- Kutu, aşağı kanalda bilmediği veriyi atlar ve raporlar.

#### Fazlar

F0 geçiş yamaları · F1 aşağı kanal toleransı · F2 zarf ve yükseltme altyapısı · F3 kutu yakalama
· F4 bulut alım ve projeksiyon · F5 sipariş · F6 kasa ve iş günü · F7 envanter · F8 söküm.
Ayrıntı: `docs/analysis/sync-donusum-plani.md`.

#### Bitti ölçütü

- Bütün şubeler yeni yukarı kanalda.
- Bütün kutuların outbox'ında eski biçimde komut sayısı 0.
- Domain ve uygulama projelerinde `ReplayContext` için yapılan arama sonuç vermiyor.

#### Sürüm kuralı

Önce bulut, sonra kutular güncellenir. Bulut son 3 kutu sürümünü destekler.

---

## T1 — F0a: Replay'de geçici hatalar kalıcı ret sayılıyor

**Tür:** Bug · **Üst kayıt:** T0

**Başlık:** [E7] Replay, beklenmeyen hatayı ve desteklenmeyen komutu kalıcı ret sayıyor; şubenin senkronu duruyor

### Açıklama

#### Belirti (kod okumasıyla bulundu)

`SyncCommandAppService.SubmitAsync`, iş kuralı dışındaki hataları da kalıcı ret olarak kaydediyor:

- **Beklenmeyen istisna ve veritabanı hatası.** Bulutun kendi hatası (bağlantı, zaman aşımı,
  dağıtım sırasında yarım kalan şema) kalıcı ret olur. Kutu komutu dead-letter'a alır ve 15
  dakikada bir aynı sebeple yeniden dener.
- **Desteklenmeyen komut** (`ReplayUnsupportedCommand`). Kutu buluttan önce güncellenirse yeni
  komut kalıcı reddedilir. Bulut sonradan güncellense bile komut kendiliğinden akmaz.

Kuyruk şube genelinde sıralı olduğu için iki durumda da şubenin bütün senkronu durur.

#### Kapsam

Bu iki durum geçici ret olur: `IsPermanentFailure = false`, kutu geri çekilerek yeniden dener.
İş kuralı retleri (`BusinessException`) bu kaydın kapsamı dışında kalır ve kalıcı olmaya devam
eder; onların kalıcı çözümü ADR 0012.

#### Kabul kriterleri

1. Replay sırasında beklenmeyen bir istisna oluştuğunda yanıt geçici rettir.
2. Replay sırasında `DbUpdateException` oluştuğunda ve aynı komutun önceki bir sonucu yoksa yanıt
   geçici rettir.
3. Desteklenmeyen komut adına verilen yanıt geçici rettir.
4. Geçici retten sonra kutudaki komut dead-letter'a alınmaz ve geri çekilmeli yeniden denemeyle
   tekrar gönderilir.
5. Bulut düzeldiğinde (hatayı üreten koşul kalktığında) aynı komut yeniden denemede uygulanır.
6. İş kuralı reddi kalıcı olmaya devam eder (mevcut testler değişmez).

---

## T2 — F0b: REST-346 güncellemesi

**İşlem:** REST-346'nın açıklamasına aşağıdaki iki bölüm **eklenir**. Mevcut metin silinmez.
Başlık değişmez.

### Eklenecek bölüm 1 — İnsan müdahalesi olmadan tetiklenen ikinci senaryo

> **Durum: kod okumasıyla bulundu, yeniden üretilmedi.**

`ReplayCatalogGuard`, `ProductOrganizationUnit` satırlarının değişme zamanına kiracı genelinde
bakıyor. Bu satırların maliyeti (`Cost`) arka plan işiyle güncelleniyor:

`RecalculateRecipeCostsJob` → `RecipeAppService.UpdateProductCostFromRecipeInternalAsync` →
`ProductManager.UpdateProductCostForOrganizationUnitAsync`

İş şu işlemlerde kuyruğa giriyor: mal kabul, tedarikçi iadesi, üretim, transfer ve malzeme
maliyetinin elle düzenlenmesi.

Senaryo:

1. Şube A'nın kutusu 10:00'da katalog eşitledi, internet 10:05'te kesildi.
2. Şube A 10:10'da sipariş açtı (katalog sürümü 10:00).
3. Şube B 10:20'de bir mal kabul yaptı. Hammaddenin maliyeti değişti, arka plan işi Şube B'nin
   ürün maliyetlerini güncelledi.
4. İnternet 11:00'de geldi. Bulut Şube A'nın 10:10 siparişini `CatalogMismatch` ile kalıcı reddeder.

Kimse katalogla oynamadı. Ayrıca kutunun **kendi** mal kabul replay'i de bulutta bu işi
tetikleyebilir. O durumda aynı kuyrukta ondan sonra gelen eski katalog sürümlü siparişler
reddedilir.

İkinci etki: satır maliyeti (`unitCost`) bulutta güncel `Cost`'tan okunuyor ve sonuç
karşılaştırmasına giriyor. Koruma geçse bile maliyet farkı `ResultMismatch` üretir.

### Eklenecek bölüm 2 — Kapsam notu

Kalıcı çözüm ADR 0012'dir: bulut siparişi yeniden hesaplamaz, katalog koruması F8'de silinir. Bu
kayıt **geçiş dönemi** düzeltmesidir; şubeler F5'e kadar replay'de kalıyor.

**Öneri (geçici düzeltme):**

- Koruma, siparişteki varyantlara daraltılır.
- Satır maliyeti bulutta yeniden okunmaz; kutunun sonucundan alınır.

Gerekçe: daraltma yalnız ilk senaryoyu çözer. Maliyet işi siparişteki ürünün maliyetini de
değiştirebildiği için ikinci senaryoyu ancak maliyetin kutudan alınması kapatır.

### Eklenecek kabul kriterleri

4. Başka bir şubede yapılan mal kabulün ürettiği maliyet güncellemesi, kesinti sırasında açılmış
   bir siparişin replay'ini reddettirmez (yeniden üretim testi düzeltmeden önce kırmızı).
5. Kutunun kendi mal kabul replay'i, aynı kuyrukta ondan sonra gelen siparişin replay'ini
   reddettirmez.
6. Satır maliyeti bulutta değişmiş olsa da sonuç karşılaştırması maliyet yüzünden uyuşmazlık
   vermez.

---

## T3 — F1: Aşağı kanalda toleranslı okuma

**Tür:** Story · **Üst kayıt:** T0

**Başlık:** [E7] Eski sürümdeki kutu yeni buluttan veri alırken durmaz: bilmediği alanı, tipi ve türü atlar

### Açıklama

#### Neden

Bulut her güncellendiğinde eski sürümdeki kutuların aşağı kanalı bugün durabilir. Alan düzeyinde
okuma zaten toleranslı (kutu yalnız kendi EF modelinde olan alanları yazıyor). Ama bunun üstündeki
kontroller eski kutuyu durduruyor (kod okumasıyla bulundu):

| # | Nokta | Davranış |
|---|---|---|
| G1 | Tanım, yapılandırma ve merkez komut kanalında protokol sürümü | Bulut farklı sürümü eşitlikle reddediyor |
| G2 | Başlangıç paketinde protokol sürümü | Kutu farklı sürümü eşitlikle reddediyor |
| G3 | Başlangıç paketinde şema sürümü | Kutu migration sürümü eşit değilse reddediyor |
| G4 | Tanım bölümünde bilinmeyen entity tipi | `BootstrapSectionNotClassified`; kanal durur |
| G5 | Tanım bölümünde kayıt sayısı | Eşitlik kontrolü; G4 tolere edilirse burada durur |
| G6 | Yapılandırma özeti | Özet protokol sürümünü içeriyor; sürüm değişince eski kutuda hiç tutmaz |
| G7 | Değişiklik akışı türleri | Kapalı liste; tasarım notu eski kutunun yeni türü reddetmesini istiyor |

Ek risk: aşağı inen bir entity'de yeni bir enum değeri.

#### Kapsam

- Bulut protokol sürümünü bir aralıkla (`[MinSupported, Current]`) kontrol eder (G1).
- Kutu, taşıma biçimi değişmemiş yeni protokol sürümlü paketi kabul eder (G2).
- Başlangıç paketinin şema kontrolü eşitlik olarak kalır; hata kutunun güncellenmesi gerektiğini
  söyler (G3). Gerekçe: başlangıç paketi tam kopyadır ve kurulum her zaman güncel sürümle yapılır.
- Bilinmeyen entity tipi atlanır, sayılır ve raporlanır (G4). Kayıt sayısı kontrolü atlananları
  hesaba katar (G5).
- Bulut, yapılandırma özetini kutunun bildirdiği protokol sürümüne göre üretir (G6).
- Değişiklik akışında tanınmayan tür atlanır, sayılır ve raporlanır (G7). İlk iş: kutu tarafında
  yeni türü reddeden kodun yeri doğrulanır.
- Yeni enum değeri için davranış spec'te kararlaştırılır. Öneri: satır atlanır ve raporlanır,
  çünkü bilinmeyen değeri işleyen bir domain dalı yoktur.
- Kutu sürümü değişince her aşağı kanal bir kez tam eşitleme yapar (ADR 0012).
- Atlanan veri sayısı kanal sağlığında görünür (REST-330).

#### Kabul kriterleri

1. Bulutun protokol sürümü bir artırıldığında, bir önceki sürümdeki kutunun tanım kanalı turu
   tamamlanır.
2. Aynı koşulda yapılandırma kanalı turu tamamlanır.
3. Aynı koşulda merkez komut kanalı turu tamamlanır.
4. Desteklenen aralığın altındaki kutu açık bir hata kodu alır.
5. Bu hata kanal sağlığı raporunda görünür.
6. Bu hatadan sonra kutunun yerel verisi değişmez.
7. Şema sürümü farklı bir başlangıç paketi reddedilir ve hata kodu kutunun güncellenmesi
   gerektiğini söyler.
8. Tanım bölümünde kutunun tanımadığı bir entity tipi olduğunda kanal turu tamamlanır.
9. Bu durumda atlanan satır sayısı kanal sağlığı raporunda görünür.
10. Bilinen tipte bir satır uygulanamazsa kayıt sayısı kontrolü hata vermeye devam eder.
11. Bulutun protokol sürümü farklı olduğunda kutudaki yapılandırma özeti tutar ve watermark
    ilerler.
12. Değişiklik akışında tanınmayan bir tür geldiğinde tur tamamlanır ve watermark ilerler.
13. Tanınmayan türdeki kayıt sayısı kanal sağlığı raporunda görünür.
14. Kutunun bilmediği bir alan içeren katalog satırı uygulanır ve bilinen alanları yazılır.
15. Yeni enum değeri taşıyan satırda kanal turu tamamlanır ve spec'te kararlaştırılan davranış
    uygulanır.
16. Kutu sürümü değiştiğinde ilk turda her aşağı kanal tam eşitleme yapar.
17. Kutu aynı sürümle yeniden başlatıldığında tam eşitleme yapılmaz.
18. Bütün kriterler, eski sözleşmeyle çalışan bir kutu istemcisinin yeni buluta karşı çalıştırıldığı
    testlerle gösterilir.

---

## T4 — F2: Olay zarfı, varsayılan işareti ve yükseltme altyapısı

**Tür:** Story · **Üst kayıt:** T0

**Başlık:** [E7] Yukarı kanal olay zarfı, model creation'da varsayılan değer işareti ve olay yükseltme altyapısı

### Açıklama

#### Amaç

Kutudan gelen aggregate durumunu (EF satır biçimi) taşıyacak zarfı, eksik alanın varsayılanını
entity modelinde tanımlama yolunu ve eski sürümlü satırı yeni sürüme çeviren altyapıyı kurmak.

#### Kapsam

- **İlk iş — deneme:** `HasSyncDefault` işaretinin EF model snapshot'ına girip boş migration
  üretip üretmediği kontrol edilir. Üretiyorsa işaret, model kurulduktan sonra bir convention ile
  eklenir.
- Zarf: `EventId`, `StreamId`, `StreamSeq`, `EventType`, `SchemaVersion`, `OccurredAt`, `BoxId`,
  `TenantId`, `OrganizationUnitId`, `ActorUserId`, `TerminalId`, `CausationId`, `PayloadHash`.
- `HasSyncDefault(değer)` model creation uzantısı. Eksik alan kuralı: işaretli → değer,
  nullable → `null`, ikisi de değil → akışta beklet.
- Upcaster kayıt defteri: satır düzeyinde `vN → vN+1` zinciri.
- Şema anlık görüntü testi: yukarı akan aggregate'lerin EF şekli.
- Altın örnekler: her sürümden bir satır, testte yükseltilip okunur.

#### Kapsam dışı

Kutuda yakalama (F3) ve bulutta projeksiyon (F4).

#### Bitti ölçütü

Kabul kriterleri faz başlarken spec'ten eklenir.

---

## T5 — F3: Kutu tarafı yakalama

**Tür:** Story · **Üst kayıt:** T0

**Başlık:** [E7] Kutu, şube aggregate'inin durumunu iş işlemiyle aynı transaction içinde outbox'a yazar

### Açıklama

#### Amaç

Yakalamayı uygulama servisi metodundan EF `SaveChanges`'e taşımak. Yeni bir metodun olay üretmeyi
unutması mümkün olmasın.

#### Kapsam

- Kutu DbContext'lerine kaydedilen `SaveChanges` yakalayıcısı. Bulutta aynı desen
  `SyncChangeOutboxCaptureInterceptor` olarak var.
- Yukarı akan aggregate kayıt defteri. Kutu/bulut işlem matrisindeki her "kutu yazar" sınıfındaki
  aggregate'in kayıtta olduğunu bir test doğrular.
- `OrderLine.LineKey` (Guid) migration'ı. Aynı ihtiyacın başka owned çocuklarda olup olmadığının
  envanteri.
- Gönderici: aggregate akışı bazında sıra. Bekletilen akış diğerlerini durdurmaz.
- **Uçtan uca eşitlik testi:** kutuda ve bulutta oluşan aggregate EF metadata'sı üzerinden alan
  alan karşılaştırılır. Elle tutulan alan listesi yoktur. Bu test F3'ten itibaren her fazın bitti
  ölçütüdür.

#### Bitti ölçütü

Kabul kriterleri faz başlarken spec'ten eklenir.

---

## T6 — F4: Bulut tarafı alım ve projeksiyon altyapısı

**Tür:** Story · **Üst kayıt:** T0

**Başlık:** [E7] Bulut, kutudan gelen aggregate durumunu yeniden hesaplamadan yansıtır

### Açıklama

#### Amaç

Kutudan gelen durumu alan, yükselten, sırayla uygulayan ve iş kuralı tutarsızlığını ret yerine
mutabakat işareti olarak kaydeden altyapı.

#### Kapsam

- Alım uç noktası. Kalıcı ret yalnız zarf, kutu kimliği ve bütünlük hatalarında.
- Akış gelen kutusu: `EventId` ile idempotent, `StreamSeq` sırasıyla. Boşluk varsa akış bekler.
- Projektör tabanı: durumu EF metadata'sı üzerinden uygular; `BootstrapRowSerializer`'ın
  çözümlerini (backing field, owned çocuk eşleştirme, `ConcurrencyStamp`'i atlama, denetim
  alanları) yeniden kullanır.
- Bulut yerel olay işleyicilerinin sınıflanması (projeksiyonda çalışır / çalışmaz) ve işaretsiz
  işleyiciyi bulan tarama testi.
- Mutabakat işaretleri: `SyncException` kaydı genişletilir. Ekran REST-300 / FED-181'de.

#### Bitti ölçütü

Kabul kriterleri faz başlarken spec'ten eklenir.

---

## T7 — F5: Siparişi yeni yukarı kanala taşı

**Tür:** Story · **Üst kayıt:** T0

**Başlık:** [E7] Sipariş, satır, ödeme ve indirim yeni yukarı kanaldan akar (gölge mod + şube bazında geçiş)

### Açıklama

Sipariş durumu ve stok tüketimi yeni yukarı kanala taşınır.

- **Gölge mod:** replay gerçek yazımı yapar; olay yalnız karşılaştırma için yansıtılır.
- **Geçiş:** şube bazında bir ayarla yapılır. Outbox'ta kalan eski komutlar eski yoldan boşaltılır.

Bitti ölçütü: eşitlik testi yeşil; gölge modda bir pilot şubede 7 gün sıfır fark. Ayrıntılı
kriterler faz başlarken spec'ten eklenir.

---

## T8 — F6: Kasa oturumu ve iş günü

**Tür:** Story · **Üst kayıt:** T0

**Başlık:** [E7] Kasa oturumu ve iş günü yeni yukarı kanaldan akar

### Açıklama

F5 ile aynı desen. İş günü kapanışı projektörde o günün bütün sipariş ve kasa akışlarının
yansıtılmış olmasını bekler. Beklerken yalnız iş günü akışı durur, diğer akışlar durmaz. Kriterler
faz başlarken spec'ten eklenir.

---

## T9 — F7: Envanter

**Tür:** Story · **Üst kayıt:** T0

**Başlık:** [E7] Envanter işlemleri ve stok hareketleri yeni yukarı kanaldan akar

### Açıklama

- Belge tipli işlemler (sayım, transfer, üretim, mal kabul, tedarikçi iadesi, satınalma siparişi
  kapatma ve iptali) durum anlık görüntüsü olarak akar.
- Stok hareketleri tek tek olay olarak akar (eklemeli defter).
- Bulutta maliyet yeniden hesaplama işi projeksiyonda çalışır: maliyet bulutun kendi türetmesidir.

Kriterler faz başlarken spec'ten eklenir.

---

## T10 — F8: Replay söküm

**Tür:** Story · **Üst kayıt:** T0

**Başlık:** [E7] Replay altyapısını ve domain'deki replay dallarını kaldır

### Açıklama

Bütün şubeler yeni yukarı kanala geçtikten ve eski outbox'lar boşaldıktan sonra kaldırılanlar:

- `SyncReplayRegistry`, `ReplayCatalogGuard`, sonuç karşılaştırması
- `SyncCommandInterceptor`, `[SyncCommand]` attribute'ları
- domain'deki `ReplayContext` dalları
- `InventoryManager.IsReplayingBranchDecision`
- satır kimliği eşlemesi (`LineIdMap`)

Önkoşul: bütün kutuların eski biçimde komut sayısı 0 (kanal sağlığında görünür).

Bitti ölçütü: domain ve uygulama projelerinde `ReplayContext` için yapılan arama sonuç vermez.

---

## T11 — REST-304 güncellemesi

**İşlem:** "Senkron ve şema uyumluluğu" bölümü aşağıdaki metinle **değiştirilir**. Diğer bölümler
değişmez.

**Gerekçe:** Mevcut metnin iki maddesi ADR 0012 ile çelişiyor:

- "Desteklenmeyen komut/protokolün kalıcı ve izlenebilir hata üretmesi" ve buna bağlı kabul
  kriteri "Uyumluluk matrisi dışındaki protokol/komut kalıcı hata üretir". ADR 0012'ye göre bulut,
  tanımadığı yeni olay sürümünü **geçici** retle bekletir. Kalıcı ret, bugünkü kuyruk tıkanmasını
  geri getirir.
- Protokol aralığı (`SyncProtocolVersion` handshake) T3'te (F1) uygulanıyor. İki kayıtta ayrı
  ayrı geliştirilmemeli.

### Yeni metin — Senkron ve şema uyumluluğu

* Senkron uyumluluk kuralları ADR 0012'dedir: önce bulut, sonra kutular güncellenir; bulut son 3
  kutu sürümünü destekler.
* Protokol sürüm aralığı ve aşağı kanal toleransı T3'te (F1) uygulanır. Bu story o sözleşmeyi
  tüketir.
* Minimum sürüm altındaki kutu açık hata koduyla bekletilir. Yerel satış verisi korunur ve kutu
  güncellenince senkron kaldığı yerden devam eder.
* Bulutun tanımadığı yeni olay sürümü geçici retle bekler.
* N-2 yükseltme yolu ve gerekiyorsa ara sürüm zinciri.
* Rollout, bir halkayı ancak o halkadaki kutuların hedeflediği bulut sürümü yayındaysa başlatır.

### Değişen kabul kriteri

- Eski: "Uyumluluk matrisi dışındaki protokol/komut kalıcı hata üretir."
- Yeni: "Bulutun tanımadığı yeni olay sürümü geçici hata üretir ve kanal sağlığında görünür;
  bulut güncellendikten sonra aynı olay kendiliğinden uygulanır."

Bağımlılıklara eklenecek madde: "T3 (F1) — protokol aralığı ve aşağı kanal toleransı."

---

## T12 — REST-300 yeniden yazımı

**İşlem:** Açıklama baştan yazılır. Başlık "Senkron mutabakat kuyruğu ve yönetici çözümleme
ekranı" olur. Durum `Postponed` kalır; T6 (F4) bu kaydı bloklar.

**Gerekçe:** Mevcut metin replay modeline göre yazılmış: "bloklu komut zinciri", "şube fiyatını
kabul et / merkez fiyatına düzelt", "kalan vakalar otomatik çözülmez". ADR 0012'de bulut iş kuralı
tutarsızlığını reddetmez, **uygular ve işaretler**. Kuyruk, uygulanmamış komutlar yerine iki ayrı
şeyi gösterir.

### Yeni açıklama

#### Kullanıcı hikâyesi

Operasyon yöneticisi olarak kutudan gelen ve bulutun tutarsız bulduğu verileri görmek ve bilinçli
bir kararla kapatmak istiyorum.

#### İlke

Bulut kutunun verisini uygular. Tutarsızlık bir işaret olarak kaydedilir ve insana gösterilir.
Sistem işareti kendiliğinden kapatmaz.

#### Kapsam

İki tür kayıt gösterilir:

1. **İşaretlenmiş fark** (veri uygulandı). Örnekler: satır fiyatı katalogdan farklı, kesinti
   sırasında pasifleşen ürün ya da kullanıcı, kasa farkı. Aksiyonlar:
   - **kabul et** (işaret kapanır)
   - **kutuya düzeltme komutu gönder** (`BranchCommand`): kararı kutu verir, sonuç yeni bir durum
     olarak yukarı akar.
2. **Bekletilen akış** (veri uygulanmadı). Olay zorunlu bir alanı taşımıyor ve alanın varsayılanı
   yok. Aksiyonlar:
   - **alanı tamamlayıp uygula**
   - **akışı iptal et**

Diğer kapsam:

- Kiracı, şube, tür ve yaş filtreleri; ham durum görüntüleme; her aksiyonda zorunlu gerekçe.
- Yaşlanma alarmı: 24 saatten eski açık kayıt için bildirim.
- Bütün aksiyonlar audit'lenir: kim, ne zaman, hangi gerekçeyle.
- Yetki: yalnız tanımlı rol çözümleme yapabilir.

#### Kabul kriterleri

1. Her işaretlenmiş fark kuyrukta görünür.
2. Her bekletilen akış kuyrukta görünür.
3. Bekletilen akış çözüldüğünde o akışın bekleyen olayları sırayla uygulanır.
4. Gerekçesiz aksiyon yapılamaz.
5. Yetkisiz kullanıcı kuyruğu göremez.
6. Kuyruk boşken ekran anlaşılır bir boş durum gösterir.

#### Bağımlılık

T6 (F4) — işaret ve bekletme kayıtları. React tarafı: FED-181.
