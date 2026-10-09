# Spec 0006 — Eski kutu yeni buluttan veri alırken durmaz

- Status: In progress
- Mode: lite
- Plan: `specs/plans/0006-plan.md`
- Jira: REST-349 `[E7-2]` (epic REST-347) · Karar: `docs/decisions/0012-senkron-olgu-outbox-toleransli-okuma.md`

> Kapsam kuralı: bu spec REST-349'un Jira metnini aşmaz. Çalışırken çıkan yeni bulgu
> `docs/analysis/sync-bekleyen-bulgular.md` dosyasına yazılır.

## Intent

Bulut her güncellendiğinde, henüz güncellenmemiş şube kutularının buluttan veri alması bugün
durabiliyor. Şube satışa devam ediyor, ama yeni fiyat, kullanıcı, reçete ve ayar kutuya
ulaşmıyor; kutu güncellenene kadar bu durum düzelmiyor. Bu iş, önce bulutun güncellendiği ve
kutuların sonradan güncellendiği dağıtımda eski kutunun buluttan veri almaya devam etmesini
sağlar: kutu bilmediği veriyi atlar, atladığını raporlar ve güncellendiğinde bir kez tam eşitleme
yapar. Kutudan buluta giden kanal bu işin kapsamında değildir.

## Requirements

Terimler:

- **Aşağı kanal:** buluttan kutuya veri taşıyan kanal (katalog, kimlik, tanım, yapılandırma,
  merkez komutları, başlangıç paketi).
- **Protokol sürümü:** bir aşağı kanalın taşıma biçiminin sürüm numarası; kanal başına ayrıdır.
- **Destek aralığı:** bulutun bir kanal için kabul ettiği en düşük ve en yüksek protokol sürümü.
- **Tam eşitleme:** kanalın, kutudaki son eşitleme noktasına bakmadan buluttaki verinin tamamını
  yeniden uygulaması.
- **Kanal sağlığı:** kutunun buluta gönderdiği kanal durum raporu.

1. **Protokol sürümü (bulut).** Tanım, yapılandırma ve merkez komutları kanallarında bulut, kutunun
   protokol sürümünü eşitlikle değil, destek aralığıyla kontrol eder.
2. **Destek aralığının altı.** Aralığın altındaki kutu açık bir hata kodu alır. Hata kanal
   sağlığında görünür. Kutunun yerel verisi değişmez.
3. **Protokol sürümü (başlangıç paketi).** Kutu, taşıma biçimi değişmemiş yeni protokol sürümlü
   başlangıç paketini kabul eder.
4. **Şema sürümü (başlangıç paketi).** Şema sürümü kontrolü eşitlik olarak kalır. Ret hatası kutunun
   güncellenmesi gerektiğini söyler.
5. **Bilinmeyen kayıt türü (tanım kanalı).** Kutunun tanımadığı kayıt türü atlanır, sayılır ve
   raporlanır. Kayıt sayısı kontrolü atlananları hesaba katar.
6. **Yapılandırma özeti.** Bulut, yapılandırma içerik özetini kutunun bildirdiği protokol sürümüne
   göre üretir.
7. **Bilinmeyen değişiklik türü (katalog ve kimlik değişiklik akışı).** Tanınmayan tür atlanır,
   sayılır ve raporlanır. Kutu tarafında bu türü reddeden kod yoktur (doğrulandı, 2026-10-08:
   kutu değişiklik kayıtlarını yalnız gelen kutusuna yazıyor); eksik olan sayma ve raporlamadır.
8. **Yeni enum değeri.** Aşağı inen bir kayıtta kutunun tanımadığı bir enum değeri geldiğinde kanal
   turu tamamlanır. Kayıt, değer olduğu gibi korunarak yazılır ve raporlanır. Kayıt atlanmaz:
   atlamak, o kayda bağlı diğer kayıtların da uygulanamamasına ve turun düşmesine yol açar.
   Bilinen bedel: o değeri işleyen kod yalnız o kayıtta hata verebilir (ör. o ürün eski kutuda
   satılamaz); diğer kayıtlar etkilenmez. Kutu güncellenince tam eşitleme kaydı yeniden yazar.
   (Karar: Talip, 2026-10-08.)
9. **Güncellemeden sonra tam eşitleme.** Kutunun sürümü değişince her aşağı kanal bir kez tam
   eşitleme yapar.
10. **Raporlama.** Atlanan veri sayısı ve tanınmayan enum değeri taşıyan kayıt sayısı kanal
    sağlığında görünür.

## Constraints & out of scope

- **Kapsam dışı:** kutudan buluta giden kanal (REST-350 … REST-356).
- **Kapsam dışı:** başlangıç paketinde şema toleransı (Requirement 4).
- **Kapsam dışı:** `docs/analysis/sync-bekleyen-bulgular.md` dosyasındaki bulgular.
- **Kısıt:** kiracı ve şube kapsamı kontrolleri değişmez; atlanan veri kutuya yazılmaz.

## Acceptance criteria

- [ ] AC-1 — Bulutun protokol sürümü bir artırıldığında, bir önceki sürümdeki kutunun tanım kanalı turu tamamlanır.
- [ ] AC-2 — Aynı koşulda yapılandırma kanalı turu tamamlanır.
- [ ] AC-3 — Aynı koşulda merkez komut kanalı turu tamamlanır.
- [ ] AC-4 — Desteklenen aralığın altındaki kutu açık bir hata kodu alır.
- [ ] AC-5 — Bu hata kanal sağlığı raporunda görünür.
- [ ] AC-6 — Bu hatadan sonra kutunun yerel verisi değişmez.
- [ ] AC-7 — Şema sürümü farklı bir başlangıç paketi reddedilir ve hata kodu kutunun güncellenmesi gerektiğini söyler.
- [ ] AC-8 — Tanım bölümünde kutunun tanımadığı bir kayıt türü olduğunda kanal turu tamamlanır.
- [ ] AC-9 — Bu durumda atlanan kayıt sayısı kanal sağlığı raporunda görünür.
- [ ] AC-10 — Bilinen türde bir kayıt uygulanamazsa kayıt sayısı kontrolü hata vermeye devam eder.
- [ ] AC-11 — Bulutun protokol sürümü farklı olduğunda kutudaki yapılandırma özeti tutar ve eşitleme noktası ilerler.
- [ ] AC-12 — Değişiklik akışında tanınmayan bir tür geldiğinde tur tamamlanır ve eşitleme noktası ilerler.
- [ ] AC-13 — Tanınmayan türdeki kayıt sayısı kanal sağlığı raporunda görünür.
- [ ] AC-14 — Kutunun bilmediği bir alan içeren katalog kaydı uygulanır ve bilinen alanları yazılır.
- [ ] AC-15 — Yeni enum değeri taşıyan kayıtta kanal turu tamamlanır, kayıt değer korunarak yazılır ve kayıt sayısı kanal sağlığında görünür.
- [ ] AC-16 — Kutu sürümü değiştiğinde ilk turda her aşağı kanal tam eşitleme yapar.
- [ ] AC-17 — Kutu aynı sürümle yeniden başlatıldığında tam eşitleme yapılmaz.
- [ ] AC-18 — Protokol aralığı kriterleri (AC-1, AC-2, AC-3, AC-4, AC-6, AC-11) ve değişiklik akışı açıkken AC-16, eski sözleşmeyle çalışan bir kutu istemcisinin yeni buluta karşı çalıştırıldığı testlerle gösterilir. Diğer kriterler bulut yanıtını taklit eden testlerle gösterilir.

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
| Spec revisions | |
| Fix rounds | |
| Review findings: real / noise | |
| Regressions introduced | |
| Bugs escaped to production | |
