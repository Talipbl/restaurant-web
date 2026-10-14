# Spec 0014 — Replay altyapısı ve domain'deki replay dalları kaldırılır

- Status: Shipped
  <!-- 2026-10-14'te Talip'in kararıyla kapatıldı. İnceleme 1 tur: 2 gerçek (plan izlenebilirliği, AC-8 test notu) düzeltildi, 2 bilgi/kalıntı B39 ve B40'ta. VERIFY açıkları kabul edilerek kapatıldı: AC-11a SQL Server uygulaması, AC-11b test adı, AC-8 ayırt edicilik. Triyaj plan 0014'te. -->
- Approved by / on: Talip, 2026-10-14 (dört karar: K1 komut yolunun tabloları tek migration ile kalkar · K2 heartbeat'teki `DeadLetteredSyncCommandCount` alanı kalır, 0 gönderilir · K3 protokol sürümü yükselmez · K4 adlandırma kalıntıları kapsam dışı, bekleyen listeye. Öz-eleştiri önerileri 1–4 kabul edildi: cihaz kuyruğu için yeni kriter yok; AC-3, AC-8, AC-5b kalır)
- Mode: lite
- Plan: `specs/plans/0014-plan.md`
- Source: REST-356 (epic REST-347, faz F8; karar: `docs/decisions/0012-senkron-olgu-outbox-toleransli-okuma.md`).
  Spec 0011 (REST-353), 0012 (REST-354) ve 0013 (REST-355) eski yolu tip tip kapattı; bu iş kalan ortak
  altyapıyı söker. Bekleyen bulgulardan B24 ve B25 bu işle kalkar (`docs/analysis/sync-bekleyen-bulgular.md`).

## Intent

Şube kutusu bugün buluta hiçbir komut göndermiyor: sipariş, ödeme, kasa, iş günü ve envanter yalnız olayla
akıyor. Buna rağmen komutu kaydeden, gönderen ve bulutta yeniden çalıştıran altyapı kodda duruyor. Bu
altyapı iki yerde zarar veriyor: yeni geliştiricide hangi yolun canlı olduğu konusunda yanlış izlenim
bırakıyor ve domain kodunda artık hiç çalışmayan replay dalları taşıyor. Bu işten sonra buluta komut
gönderen ve bulutta komut yeniden çalıştıran hiçbir kod kalmaz; domain ve uygulama katmanında replay
bağlamı aranınca sonuç çıkmaz. Kutu saati yakalama, şube olay sırası ve başlangıç paketi ile
projeksiyondaki yan etki bastırma korunur. Sistem production'da olmadığı için eski outbox'ların boşalması
beklenmez; geliştirme kutuları yeniden kurulur. İsim kalıntılarının temizliği ve ekranlardaki alan adları bu
işin dışında kalır.

## Terimler

Spec 0008–0013'teki terimler (olay, eski yol, yeni yol, gönderim sırası) aynı anlamla kullanılır. Ek olarak:

- **Komut yolu:** kutunun bir işlemi komut olarak kaydedip buluta gönderdiği ve bulutun komutu yeniden
  çalıştırdığı eski hat. Merkezden şubeye giden **şube komutu** (`BranchCommand`) komut yolu değildir; kalır.
- **Replay bağlamı:** bulutun bir komutu yeniden çalıştırırken domain koduna verdiği işlem kimliği ve zamanı.
- **Kutu saati yakalama:** şube işleminin iş zamanını kutunun bulutla hizalı saatinden almak.

## Requirements

### R1 — Kutu buluta komut göndermez

- R1a. Kutu hiçbir işlemi komut olarak kaydetmez.
- R1b. Kutu komut göndermek için bulutu çağırmaz.
- R1c. Kutunun durum ve sağlık raporu, olay hattının sayılarını vermeye devam eder.

### R2 — Bulut komut kabul etmez ve yeniden çalıştırmaz

- R2a. Bulut komut göndermek için ayrılmış uç noktayı sunmaz.
- R2b. Bulutta bir komutu çözüp yeniden çalıştıran kayıt defteri ve sonuç karşılaştırması yoktur.
- R2c. Merkezden şubeye giden şube komutu çalışmaya devam eder ve komut, kutunun yazdığı olayın merkez
  komutunu göstermesiyle tamamlanır (spec 0013 R1d).

### R3 — Domain replay bağlamını bilmez

- R3a. Domain ve uygulama kodunda "bu işlem bulutta yeniden çalıştırılıyor" diye dallanan kod yoktur.
- R3b. Komuta eklenti toplama düzeneği (B25) yoktur.
- R3c. Eski yoldan giden komutun stok hareketi olay yakalamasından saklanmaz (B24); yakalama her
  işlemde aynı kuralla çalışır.

### R4 — Korunan davranışlar

- R4a. Kutu şube işleminin iş zamanını kutu saatinden alır; iş günü tarihi ve buluta giden zamanlar kutu
  saatine göre yazılır.
- R4b. Kutunun olaylarına verdiği şube sırası artmaya devam eder; yeniden başlatılan kutu sırayı
  olay kayıtlarındaki en büyük değerden sürdürür.
- R4c. Başlangıç paketi uygulanırken ve bulut kutudan gelen durumu yansıtırken fiziksel yan etkiler
  (mutfak fişi, stok tüketimi) bastırılmaya devam eder.
- R4d. Her yerel olay işleyicisi için davranış sınıflaması zorunluluğu sürer.

### R5 — Eski yolun verisi kalkar

- R5a. Komut outbox'ı, komut gelen kutusu ve komut reddi kaydı veritabanında yoktur; tek migration ile kalkar.
- R5b. Olay hattının senkron hata kaydı (mutabakat işareti, olay reddi) çalışmaya devam eder.
- R5c. Başlangıç paketi kapsam testi, kalkan kayıtlar için istisna aramaz.

### R6 — Kablo sözleşmesi

- R6a. Kutunun heartbeat'indeki ve durum ucundaki komut alanları yerinde kalır; sayılar her zaman 0, yaş ve
  son başarı zamanı her zaman boş gönderilir (karar K2; plan 0014 risk 1 ile dört alana genişletildi,
  Talip, 2026-10-14).
- R6b. Protokol sürümü yükselmez (karar K3). Komut ucunu çağıran eski kutu uç noktayı bulamaz.

## Constraints & out of scope

- Kapsam dışı, bekleyen listeye yazılır (karar K4): `ReplayBehavior*` ve `ReplayEventInterceptor`
  adları; `ReplayCommandId` alanı (`BranchCommand`, `BranchCommandInbox` ve DTO'lar); komut sırası üretecinin
  adı; heartbeat alanının ve `StockCommands` kanal adının yeniden adlandırılması.
- React arayüzü ve cihaz DTO'sundaki alan adları değişmez.
- Olay yolunun davranışı değişmez: zarf, projektör, bariyer ve alım kuralları aynı kalır.
- Şube komutunun (merkez komutu) davranışı değişmez.
- Eski outbox'ta bekleyen komut boşaltılmaz; geliştirme kutuları yeniden kurulur (plan §4 madde 5).
- Silinen koda ait testler silinebilir; canlı bir davranışı sabitleyen test taşınır. Silinen her test
  planda tek tek gerekçelendirilir ve onaya sunulur (AGENTS.md kural 5).
- SQL Server üzerinde migration uygulaması testlerde (SQLite) görünmez; kanıt listesi VERIFY'a yazılır.

## Acceptance criteria

- [ ] AC-1 — `Restaurant.*.Domain` ve `Restaurant.*.Application` projelerinde `ReplayContext` araması sonuç vermez.
- [ ] AC-2a — Çözümde `SyncReplayRegistry` araması sonuç vermez.
- [ ] AC-2b — Çözümde `SyncCommandInterceptor` araması sonuç vermez.
- [ ] AC-2c — Çözümde `SyncCommandAttribute` ve `[SyncCommand` araması sonuç vermez.
- [ ] AC-3 — Bulutun komut gönderme uç noktası yoktur: komut gönderen istek 404 alır (test).
- [ ] AC-4 — Kutuda komut kaydı, komut gönderimi ve komut ölçüsü sınıfları yoktur; kutu başlatıldığında
  bağımlılık çözümü hatasız tamamlanır (kutu smoke testi).
- [ ] AC-5a — `[BranchOperation]` ile işaretli bir işlem kutu saatiyle yazılır: işlemin `OccurredAt` ve
  oluşturma zamanı kutu saatidir (test).
- [ ] AC-5b — Şube işlemi dışında yazılan kayıt ABP saatini kullanır (test).
- [ ] AC-6 — Kutu yeniden başlatıldığında sıradaki şube sırası, olay kayıtlarındaki en büyük sıradan büyüktür (test).
- [ ] AC-7a — Başlangıç paketi uygulanırken `SuppressExternalEffect` işaretli işleyici çalışmaz (mevcut test geçer).
- [ ] AC-7b — Projeksiyon sırasında `SuppressExternalEffect` işaretli işleyici çalışmaz (mevcut test geçer).
- [ ] AC-7c — Sınıflanmamış yerel olay işleyicisi uygulamayı açtırmaz (mevcut tarama testi geçer).
- [ ] AC-8 — Eski yoldan komut bulunmadığı için stok hareketi olayı her işlemde yakalanır: aynı iş biriminde
  sipariş işlemi sonrası stok hareketi olay olarak yazılır (test; B24).
- [ ] AC-9 — Şube komutu merkezden verilir, kutu olay yazar, bulut komutu tamamlandı yapar (mevcut test geçer).
- [ ] AC-10 — Başlangıç paketi kapsam testi, silinen kayıtlar için istisna listesi olmadan geçer.
- [ ] AC-11a — Migration `Sync_*` komut tablolarını ve komut reddi kaydının komut gelen kutusu bağını kaldırır
  (migration betiği okunur ve kanıta yazılır).
- [ ] AC-11b — Olay hattının hata kaydı, migration sonrasında yazılabilir ve okunabilir (test).
- [ ] AC-12 — Heartbeat yükü dört komut alanını sabit değerle taşır: `PendingSyncCommandCount` ve
  `DeadLetteredSyncCommandCount` 0, `OldestPendingSyncCommandAgeSeconds` ve `LastCommandSyncSuccessAt` boş (test).
- [ ] AC-12b — Kutu durum ucu dört komut alanını sabit değerle döner: `PendingCommandCount` ve
  `DeadLetteredCommandCount` 0, `OldestPendingCommandAgeSeconds` ve `LastCommandSyncSuccessAt` boş (test).
- [ ] AC-13 — Protokol sürüm sabitleri bu işte değişmez (diff kanıtı).
- [ ] AC-14 — `KUTU-REHBERI.md`, `docs/pitfalls.md`, `modules/restaurant.sync/SYNC-EVENTS.md`,
  `docs/architecture.md` ve `docs/domain.md` içinde komut yolunu canlı gibi anlatan cümle yoktur (belge taraması).
- [ ] AC-15 — `docs/analysis/sync-bekleyen-bulgular.md` içinde B24 ve B25 kapalı işaretlidir; K4'ün
  kalıntı listesi yeni bir satır olarak yazılıdır.

## Definition of Done

- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Learning pass done (`docs/conventions.md` "Öğrenme turu"): pitfall / ADR added, or "nothing new" stated
- [ ] Spec moved to `specs/done/` (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | 1 (R6a dört alana genişletildi) |
| Fix rounds | 1 (inceleme) |
| Review findings: real / noise | 2 / 0 (2 bekleyen listeye: B39, B40) |
| Regressions introduced | 0 bilinen |
| Bugs escaped to production | — (sistem production'da değil) |
