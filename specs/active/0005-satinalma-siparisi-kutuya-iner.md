# Spec 0005 — Satınalma siparişi ve tedarikçi kutuya iner

- Status: In progress
- Approved by / on: Talip, 2026-10-08 (üç karar: açık sipariş yalnız eklenir · tedarikçi kiracı geneli, bootstrap değişmez · arayüz kapsam dışı)
- Mode: lite
- Plan: `specs/plans/0005-plan.md`
- Source: REST-344 (karar: `docs/analysis/kutu-bulut-islem-matrisi.md` K2, 2026-10-04)

## Intent

Kutusu aktive edilmiş bir şube, kutu kurulduktan sonra merkezden gönderilen satınalma siparişleri
için mal kabul yapamıyor: sipariş kutuya hiç gelmiyor. Bu iş, gönderilmiş siparişleri ve
tedarikçileri kutuya düzenli olarak indirir. Ayrıca gönderilmiş bir siparişin kapatılmasını ve
iptalini şubenin kararına bağlar. Böylece merkez, şubenin henüz buluta ulaşmamış bir mal kabulünü
görmeden siparişi iptal edemez. Sipariş hazırlama, onay ve gönderim merkezde kalır; mal kabulün
siparişten bağımsız yapılması bu işin konusu değildir.

## Terimler

- **Gönderilmiş sipariş:** durumu `Sent` olan satınalma siparişi. Mal kabul yalnız bu durumda
  yapılabilir.
- **Açık sipariş:** bulutta durumu `Sent` olan sipariş. Kapanan ya da iptal edilen sipariş açık
  değildir.
- **Tanım kanalı:** kutunun hammadde ve reçete tanımlarını buluttan 2 dakikada bir çektiği kanal
  (REST-327, `DEFINITION-SYNC.md`).
- **Şube komutu:** merkez portalından başlatılıp kutuda çalıştırılan işlem (REST-329,
  `INVENTORY-AUTHORITY.md`).
- **Kutulu şube:** aktif kutusu olan şube. **Kutusuz şube:** aktif kutusu olmayan şube.

## Requirements

1. Kutulu şubenin açık siparişleri, tanım kanalının bir sonraki başarılı turunda kutuda bulunur.
2. Kutuya inen siparişin satır numaraları buluttakiyle aynıdır.
3. Kutuda zaten bulunan bir sipariş, tanım kanalından gelen içerikle değiştirilmez. Gönderimden
   sonra siparişe yalnız şube yazar; kanal bu yazmaları geri alamaz.
4. Kiracının bütün tedarikçileri ve tedarikçi-hammadde fiyatları tanım kanalıyla kutuya iner.
   Bulutta silinen tedarikçi kutuda da silinmiş görünür.
5. Kutulu şubede gönderilmiş bir siparişi buluttan doğrudan kapatmak ya da iptal etmek reddedilir.
   Aynı işlem şube komutu olarak kutuya gönderilir.
6. Kutu bu iki komutu çalıştırır ve sonuç, diğer kutu işlemleri gibi buluta aktarılır.
7. Siparişte teslim alınmış mal varken gelen iptal komutu kutuda reddedilir. Ret, komutun
   durumunda buluta bildirilir.
8. Gönderim öncesi işlemler (hazırlama, satır düzenleme, onay, gönderim, gönderim öncesi iptal)
   kutulu şubede de bulutta doğrudan çalışmaya devam eder.
9. Kutusuz şubede hiçbir sipariş işleminin davranışı değişmez.

## Constraints & out of scope

- Kanal yalnız kutunun kendi şubesinin siparişlerini taşır. Başka şubenin siparişi kutuya inmez
  (kiracı/şube izolasyonu; ihlal P0).
- Siparişin satır numarasının korunduğu SQL Server üzerinde kanıtlanır. SQLite test ortamı bunu
  kanıtlamaz.
- Yeni bir kanal, uç nokta ya da ayar açılmaz. Mevcut `Sync.DefinitionSyncEnabled` ve
  `Sync.InventoryCommandRoutingEnabled` ayarları yeterlidir.
- Dağıtım sırası: önce bulut, sonra kutular. Eski sürümdeki kutu yeni içeriği yok sayar ve
  hammadde/reçete aynasını uygulamaya devam eder.
- **Kapsam dışı:** portalda ya da kutu arayüzünde kapat/iptal düğmesi; kutuda şube müdürünün
  siparişi kendisinin kapatması (yalnız portal komutu); mal kabulü siparişten bağımsızlaştırmak;
  kutudan önce bulutta iptal edilmiş, kutuya hiç inmemiş siparişler için ayrı bir temizlik.

## Acceptance criteria

- [ ] AC-1 — Kutu aktive edildikten sonra bulutta gönderilen sipariş, tanım kanalının bir sonraki
  başarılı turundan sonra kutuda bulunur.
- [ ] AC-2 — AC-1'deki sipariş için kutuda mal kabul yapılabilir.
- [ ] AC-3 — Kutuya inen iki satırlı bir siparişin satır numaraları buluttakilerle aynıdır
  (SQL Server).
- [ ] AC-4 — Kutudaki mal kabul buluta aktarılınca bulutta aynı sipariş satırlarının teslim
  miktarı artar.
- [ ] AC-5 — Kutuda kısmen teslim alınmış sipariş, tanım kanalı aynı içeriği iki kez uyguladıktan
  sonra da kutudaki teslim miktarını korur.
- [ ] AC-6 — Kutuda kapanmış ama bulutta hâlâ açık görünen sipariş, kanal turundan sonra kutuda
  kapalı kalır.
- [ ] AC-7 — Başka şubenin açık siparişi kutunun aldığı içerikte bulunmaz.
- [ ] AC-8 — Kutuda bulunmayan, bootstrap sonrasında eklenmiş tedarikçi kanal turundan sonra
  kutuda bulunur.
- [ ] AC-9 — Bootstrap sonrasında eklenen tedarikçi-hammadde fiyatı kanal turundan sonra kutuda
  bulunur.
- [ ] AC-10 — Bulutta silinen tedarikçi kanal turundan sonra kutuda silinmiş görünür.
- [ ] AC-11 — Kutulu şubede gönderilmiş siparişi buluttan doğrudan kapatma isteği reddedilir ve
  bulut veritabanında sipariş değişmez.
- [ ] AC-12 — Kutulu şubede gönderilmiş siparişi buluttan doğrudan iptal isteği reddedilir ve
  bulut veritabanında sipariş değişmez.
- [ ] AC-13 — Portaldan kuyruğa bırakılan kapatma komutu kutuda siparişi kapatır; komut, kutunun
  sonucu buluta aktarıldıktan sonra tamamlanmış olur.
- [ ] AC-14 — Portaldan kuyruğa bırakılan iptal komutu, teslim alınmış mal yokken kutuda siparişi
  iptal eder ve sonuç buluta aktarılır.
- [ ] AC-15 — Kutuda kısmen teslim alınmış (buluta henüz aktarılmamış) siparişe gelen iptal komutu
  kutuda reddedilir; buluttaki komutun durumu "reddedildi" olur ve sipariş iki tarafta da iptal
  edilmemiştir.
- [ ] AC-16 — Kutulu şubede onaylanmış (henüz gönderilmemiş) sipariş bulutta doğrudan iptal
  edilebilir.
- [ ] AC-17 — Kutusuz şubede gönderilmiş sipariş bulutta doğrudan kapatılabilir ve iptal
  edilebilir.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent review done; real findings fixed, noise rejected with written rationale
- [ ] Docs / ADRs updated if behavior or architecture changed (`DEFINITION-SYNC.md`,
  `INVENTORY-AUTHORITY.md`, `KUTU-REHBERI.md` §8, `docs/decisions/0011-…`)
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
