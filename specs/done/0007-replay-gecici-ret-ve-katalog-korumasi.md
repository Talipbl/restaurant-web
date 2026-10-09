# Spec 0007 — Kesintiden dönen şubenin senkronu buluttaki değişiklik ve hata yüzünden durmaz

- Status: Shipped
  <!-- 2026-10-09'da Talip'in onayıyla kapatıldı. Bir inceleme turu yapıldı; 8 bulgunun tamamı gürültü
       sayıldı (gerekçe: replay yapısı epic REST-347 içinde yeniden yazılacak). VERIFY yapılmadı. -->
- Mode: lite
- Plan: `specs/plans/0007-plan.md`
- Jira: REST-348 `[E7-2]` (F0a) · REST-346 `[E7-2]` (F0b) · bekleyen bulgu B6, B7, B9 (2026-10-09 kapsama alındı) · epic REST-347 · Karar: `docs/decisions/0012-senkron-olgu-outbox-toleransli-okuma.md`

> Kapsam kuralı: bu spec REST-348, REST-346 ve bekleyen bulgu B6, B7, B9'u kapsar (Talip, 2026-10-09).
> Çalışırken çıkan yeni bulgu `docs/analysis/sync-bekleyen-bulgular.md` dosyasına yazılır.
>
> Bu iş bir **geçiş dönemi** düzeltmesidir. Kalıcı çözüm ADR 0012'dir: bulut siparişi yeniden
> hesaplamaz ve katalog koruması REST-356'da silinir. Şubeler REST-353'e kadar replay'de kalır.

## Intent

Şube kutusu internet kesintisinde satışa devam eder; bağlantı gelince bulut kutunun işlemlerini
sırayla yeniden uygular (replay). Bugün iki durumda bulut bir işlemi kalıcı reddediyor ve kuyruk
sıralı olduğu için şubenin bütün senkronu insan müdahalesine kadar duruyor: (1) bulutun kendi
geçici hatası ya da kutunun buluttan önce güncellenmesi, (2) kesinti sırasında kiracıda herhangi
bir katalog kaydının değişmesi — bir fiyat düzenlemesi ya da başka bir şubedeki mal kabulün
tetiklediği maliyet güncellemesi bile. Bu iş, ilk durumda bulutun komutu geçici reddetmesini ve
kutunun kendiliğinden yeniden denemesini; ikinci durumda bulutun kutuda yapılmış satışı kendi güncel kataloğuyla
yeniden hesaplamamasını ve yeniden doğrulamamasını sağlar: satırın fiyatı, KDV oranı, maliyeti,
seçenekleri ve kampanya indirimi kutunun kaydından alınır. İş kuralı retlerinin genel çözümü ve katalog korumasının
koddan silinmesi bu işin kapsamında değildir.

## Requirements

Terimler:

- **Replay:** bulutun, kutunun kesintide yaptığı işlemi kutudan gelen komutla yeniden uygulaması.
- **Kalıcı ret:** bulutun komutu "yeniden deneme anlamsız" diye reddetmesi. Kutu komutu
  dead-letter'a alır; dead-letter 15 dakikada bir yeniden denenir.
- **Geçici ret:** bulutun komutu "sonra tekrar dene" diye reddetmesi. Kutu komutu dead-letter'a
  almaz, geri çekilerek (15 saniyeden başlayıp en çok 15 dakika) yeniden gönderir.
- **Katalog sürümü:** kutunun siparişi açtığı anda elindeki son katalog eşitlemesinin zamanı.
- **Katalog koruması:** bulutun sipariş komutunu uygulamadan önce, katalog sürümünden sonra
  katalogda değişiklik olup olmadığını kontrol etmesi.
- **Satır maliyeti / satır fiyatı:** sipariş satırına satış anında donmuş olarak yazılan birim
  maliyet ve birim fiyat.

### A. Geçici ret (REST-348)

1. **Beklenmeyen hata.** Replay sırasında iş kuralı dışında beklenmeyen bir hata oluşursa bulut
   komutu geçici reddeder.
2. **Veritabanı hatası.** Replay sırasında veritabanı yazma hatası oluşursa ve aynı komutun daha
   önce kaydedilmiş bir sonucu yoksa bulut komutu geçici reddeder. Önceki bir sonuç varsa o sonuç
   döner (bugünkü davranış).
3. **Desteklenmeyen komut.** Bulutun tanımadığı komut adı, komut sürümü ya da kayıt türü geçici
   reddedilir. Bulut sonradan güncellenince komut kendiliğinden uygulanır.
4. **Yeniden deneme.** Geçici retten sonra kutu komutu dead-letter'a almaz; geri çekilerek
   yeniden gönderir. Hatanın sebebi kalkınca komut uygulanır ve kuyruk devam eder.
5. **Görünürlük.** Geçici ret, bulutta senkron hata kaydı olarak tutulur: ilk retle açılır, her
   yeniden denemede deneme sayısı artar, komut uygulanınca kendiliğinden kapanır (bugünkü kalıcı
   ret kaydıyla aynı yaşam döngüsü). *(K2.)* Bilinen bedel: kalıcı nitelikte olup iş kuralı
   olarak işaretlenmemiş bir hata (ör. komutun bağlı olduğu kaydın bulunamaması) bundan sonra
   düzelene kadar yeniden denenir; bu kayıt onu görünür kılar.
6. **İş kuralı reddi değişmez.** İş kuralı retleri, yetki retleri ve çözülemeyen komut içeriği
   kalıcı ret olmaya devam eder.

### B. Kutuda yapılmış satış bulutta yeniden sorgulanmaz (REST-346 + B6 + B7 + B9)

Satış kutuda, o anki kataloğa göre yapıldı ve müşteri ödedi. Replay'de bulut bu satışı kendi
güncel kataloğuyla yeniden hesaplamaz ve yeniden doğrulamaz; satırın satış anındaki değerlerini
kutunun kaydından alır. Bu kural yalnız replay için geçerlidir.

7. **Satır değerleri kutudan alınır.** Bulut satırı kutunun kaydettiği değerlerle yazar: fiyat,
   KDV oranı, maliyet, seçenek adı ve seçenek ek ücreti. Kutuda maliyet boşsa bulutta da boş
   kalır. *(K1; B6 bu kuralla kapanır.)*
7a. **Kampanya indirimi kutudan alınır.** Bulut replay'de kampanya indirimini kendi güncel
   kampanyalarıyla yeniden hesaplamaz; satırın indirim tutarını ve kampanyasını kutunun
   kaydından yazar. Kesinti sırasında başlayan, biten ya da değişen kampanya replay'i
   reddettirmez. *(K5; B9 bu kuralla kapanır.)*
8. **Satış uygunluğu yeniden kontrol edilmez.** Bulut replay'de şu kontrolleri yapmaz:
   ürünün etkin bir menüde olması, ürünün şubede satışa açık olması, seçeneğin şubede satışa açık olması, seçeneğin ürünün
   grubuna atanmış olması, zorunlu grubun seçilmiş olması, tekli seçim grubunda tek seçim olması.
   *(B7 bu kuralla kapanır.)*
9. **Silinmiş kayıt.** Kesinti sırasında silinmiş bir ürün varyantı ya da seçenek içeren satış
   uygulanır; satır kutunun kaydettiği değerlerle yazılır. *(K3.)*
10. **Kiracı sınırı korunur.** Satırdaki ürün varyantı ya da seçenek siparişin kiracısına ait
    değilse ya da hiç yoksa bulut komutu kalıcı reddeder.
11. **Katalog koruması sipariş için çalışmaz.** Kesinti sırasında katalogda yapılan hiçbir
    değişiklik (fiyat, KDV, ürün, kategori, menü, seçenek, masa, departman, başka şubenin
    maliyet güncellemesi) sipariş replay'ini reddettirmez. *(K4; Jira'daki
    "siparişteki varyantlara daraltma" önerisinin yerine geçer.)*
12. **Maliyet güncellemesi.** Arka plandaki maliyet güncellemesi (mal kabul, tedarikçi iadesi,
    üretim, transfer, malzeme maliyetinin elle düzenlenmesi sonrası) siparişin replay'ini
    reddettirmez. Bu, güncellemeyi kutunun kendi mal kabul replay'i tetiklediğinde de geçerlidir.
13. **Sonuç karşılaştırması.** Kutunun sonucu ile bulutun sonucu karşılaştırılırken 7. ve 7a. maddedeki
    değerler uyuşmazlık üretmez, çünkü hepsi kutudan alınır.
14. **Takılı komutlar.** Bu değişiklik yayınlanmadan önce katalog koruması, satış uygunluğu
    kontrolü ya da beklenmeyen hata yüzünden kalıcı reddedilmiş ve kutuda dead-letter'da bekleyen
    komut, yayından sonraki ilk yeniden denemede (en geç 15 dakika) uygulanır. İnsan müdahalesi
    gerekmez.

## Kararlar (Talip, 2026-10-09)

- **K1** — Replay'de satır değerleri (fiyat, KDV oranı, maliyet, seçenek adı ve ek ücreti) kutudan alınır.
- **K2** — Geçici ret senkron hata kaydı açar; komut uygulanınca kayıt kapanır.
- **K3** — Kesintide silinmiş ürün varyantı ya da seçenek içeren satış kabul edilir.
- **K4** — Katalog korumasının katalog kısmı sipariş replay'inde çalışmaz (Jira'daki daraltma önerisinin yerine).
- **K5** — Kampanya indirimi de kutudan alınır (B9 kapsama alındı).

## Constraints & out of scope

- **Kısıt:** kiracı, şube ve kutu kimliği doğrulaması değişmez. Satır değerleri yalnız
  doğrulanmış kutunun kendi şubesine ait replay komutundan kabul edilir.
- **Kısıt:** bulutta doğrudan açılan siparişte satır değerleri ve satış uygunluğu kontrolleri
  bugünkü gibi çalışır.
- **Kısıt:** reçete kısmının korumadaki davranışı (REST-341, ADR 0010) değişmez.
- **Kapsam dışı:** iş kuralı retlerinin kalıcı çözümü (ADR 0012, REST-347).
- **Kapsam dışı:** katalog korumasının koddan silinmesi (REST-356).
- **Kapsam dışı:** senkron hata kayıtları için ekran.
- **Kapsam dışı:** `docs/analysis/sync-bekleyen-bulgular.md` dosyasındaki diğer bulgular.

## Acceptance criteria

Geçici ret (REST-348):

- [ ] AC-1 — Replay sırasında beklenmeyen bir hata oluştuğunda yanıt geçici rettir.
- [ ] AC-2 — Replay sırasında veritabanı yazma hatası oluştuğunda ve aynı komutun önceki sonucu yoksa yanıt geçici rettir.
- [ ] AC-3 — Veritabanı yazma hatası oluştuğunda ve aynı komutun önceki sonucu varsa o sonuç döner.
- [ ] AC-4a — Bulutun tanımadığı komut adına verilen yanıt geçici rettir.
- [ ] AC-4b — Bulutun tanımadığı komut sürümüne verilen yanıt geçici rettir.
- [ ] AC-5 — Geçici retten sonra kutudaki komut, aynı komutta 12. geçici rete kadar dead-letter'a alınmaz ve geri çekilmeli yeniden denemeyle tekrar gönderilir. (12. retten sonra kutu komutu dead-letter'a alır ve 15 dakikada bir yeniden dener; kutu değişmez — Talip, 2026-10-09.)
- [ ] AC-6 — Hatayı üreten koşul kalktığında aynı komut yeniden denemede uygulanır ve sıradaki komut ardından uygulanır.
- [ ] AC-7 — Geçici ret bulutta senkron hata kaydı açar; komut uygulanınca kayıt kapanır.
- [ ] AC-8 — İş kuralı reddi kalıcı olmaya devam eder (mevcut testler değişmez).

Kutuda yapılmış satış (REST-346, B6, B7, B9). Her senaryo "kesinti sırasında bulutta değişti" koşuluyla
sınanır; AC-9, AC-14, AC-17 ve AC-20 için yeniden üretim testi düzeltmeden önce kırmızıdır:

- [ ] AC-9 — Siparişte bulunmayan bir ürünün fiyatı değişirse sipariş replay'i uygulanır.
- [ ] AC-10 — Siparişteki ürünün fiyatı değişirse replay uygulanır ve satır kutunun fiyatıyla yazılır.
- [ ] AC-11 — AC-10 durumunda sipariş toplamı kutudaki toplamla aynıdır.
- [ ] AC-12 — Siparişteki ürünün KDV oranı değişirse replay uygulanır ve satır kutunun KDV oranıyla yazılır.
- [ ] AC-13 — Siparişteki seçeneğin şube ek ücreti değişirse replay uygulanır ve seçenek kutunun ek ücretiyle yazılır.
- [ ] AC-14 — Başka bir şubedeki mal kabulün ürettiği maliyet güncellemesi sipariş replay'ini reddettirmez.
- [ ] AC-15 — Kutunun kendi mal kabul replay'i, aynı kuyrukta ondan sonra gelen siparişin replay'ini reddettirmez.
- [ ] AC-16 — Bulutta satır maliyeti değişmiş olsa da replay uygulanır ve satır kutunun maliyetiyle yazılır.
- [ ] AC-17 — Kutuda satır maliyeti boşsa bulutta da boş yazılır.
- [ ] AC-18 — Siparişteki ürün menüden çıkarılırsa replay uygulanır.
- [ ] AC-19 — Siparişteki seçenek şubede satışa kapatılırsa replay uygulanır.
- [ ] AC-19b — Siparişteki ürün şubede satışa kapatılırsa replay uygulanır.
- [ ] AC-20 — Siparişteki ürünün seçenek grubu zorunlu yapılırsa replay uygulanır.
- [ ] AC-21 — Siparişteki ürün varyantı silinirse replay uygulanır.
- [ ] AC-22 — Siparişteki seçenek silinirse replay uygulanır.
- [ ] AC-23 — Satırdaki ürün varyantı başka bir kiracıya aitse komut kalıcı reddedilir.
- [ ] AC-24 — Satırdaki ürün varyantı hiç yoksa komut kalıcı reddedilir.
- [ ] AC-25 — Bulutta doğrudan açılan siparişte satır fiyatı, KDV oranı ve maliyeti bugünkü gibi buluttan çözülür.
- [ ] AC-26 — Bulutta doğrudan açılan siparişe menüde olmayan ürün eklenemez (bugünkü davranış).
- [ ] AC-27 — Katalog koruması yüzünden kalıcı reddedilmiş bir komut, değişiklikten sonraki ilk yeniden denemede uygulanır.
- [ ] AC-28 — Kesinti sırasında siparişteki ürüne uygulanan kampanya sona ererse replay uygulanır ve satır kutunun indirimiyle yazılır.
- [ ] AC-29 — Kesinti sırasında siparişteki ürün için yeni bir kampanya başlarsa replay uygulanır ve satıra bulutun kampanyası uygulanmaz.
- [ ] AC-30 — Kesinti sırasında kampanyanın indirim oranı değişirse replay uygulanır ve satır kutunun indirimiyle yazılır.
- [ ] AC-31 — Bulutta doğrudan açılan siparişte kampanya indirimi bugünkü gibi buluttan hesaplanır.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [x] `scripts/check` green
- [x] Independent review done; real findings fixed, noise rejected with written rationale
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Learning pass done (`docs/conventions.md` "Öğrenme turu"): pitfall / ADR added, or "nothing new" stated
- [x] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 0 |
| Fix rounds | 0 |
| Review findings: real / noise | 0 / 8 (tamamı gürültü: replay yapısı REST-347'de değişecek) |
| Regressions introduced | 0 bilinen |
| Bugs escaped to production | — (henüz sahada değil) |
