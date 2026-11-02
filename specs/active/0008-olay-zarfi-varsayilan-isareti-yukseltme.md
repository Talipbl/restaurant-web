# Spec 0008 — Yukarı kanal olay zarfı, varsayılan değer işareti ve olay yükseltme

- Status: In progress
- Approved by / on: Talip, 2026-10-09 (dört karar: pencere biçim sürümüyle ölçülür · iş yalnız okuma kararını üretir · yukarı akan liste bu işte kurulur · gerçek alana işaret konmaz; üç açık: özet yalnız gövde · zarf alanı başına kriter · eksik yükseltici açılışı durdurmaz)
- Mode: lite
- Plan: `specs/plans/0008-plan.md`
- Source: REST-350 (epic REST-347, faz F2; karar: `docs/decisions/0012-senkron-olgu-outbox-toleransli-okuma.md`)

## Intent

Kutu, şubede yazdığı aggregate'in son durumunu buluta olay olarak gönderecek (ADR 0012). Bu iş,
o olayın taşınacağı zarfı ve bulutun eski sürümlü bir kutudan gelen olayı bugünkü sürüme çevirip
okuyabilmesini sağlayan kuralları kurar. Geliştirici, olayda eksik gelen bir alanın alacağı
değeri entity modelinde tanımlar; bulut eksik alanı bu tanıma göre doldurur ya da olayın
bekletilmesi gerektiğini söyler. Böylece bir alanın eksik gelmesi sessizce yanlış veri (ör. 0 TL
fiyat) üretmez. Yukarı akan bir entity'nin şekli değişince bunu bir test fark ettirir. Kutuda
olayın yakalanması (REST-351) ve bulutta olayın tablolara yansıtılması, bekletilmesi ve
reddedilmesi (REST-352) bu işin konusu değildir: bu iş, o adımların kullanacağı kararı üretir.

## Terimler

- **Olay:** kutunun yukarı gönderdiği tek kayıt. Zarf + gövdeden oluşur.
- **Gövde:** aggregate'in EF satır biçimindeki durumu (`BootstrapRow`): değerler EF sütun adıyla,
  owned çocuklar iç içe. Başlangıç paketinin kullandığı biçimin aynısıdır.
- **Zarf:** gövdenin çevresindeki kimlik ve sıra bilgisi (Requirements R1).
- **Olay tipi:** zarftaki ad; hangi aggregate'in (ya da stok hareketinin) durumunu taşıdığını söyler.
- **Şema sürümü:** bir olay tipinin gövde biçiminin sürümü; tamsayı, 1'den başlar. Her olay tipinin
  sürümü ayrıdır.
- **Yukarı akan aggregate:** kutuda yazılıp buluta olay olarak giden aggregate. Liste R7'de.
- **Varsayılan işareti:** bir alana, veritabanı şemasını değiştirmeden, "olayda eksik gelirse bu
  değeri al" bilgisini ekleyen tanım. Entity'nin model tanımında yazılır.
- **Yükseltici (upcaster):** bir olay tipinin `vN` gövdesini `vN+1` gövdesine çeviren dönüşüm.
- **Okuma kararı:** bulutun bir olay için ürettiği sonuç: *uygulanabilir*, *bekletilmeli*, *geçici
  ret*, *kalıcı ret* (R5).
- **Altın örnek:** bir olay tipinin bir şema sürümünden saklanmış gerçek biçimli gövdesi.

## Requirements

**R1 — Zarf.** Her olay şu alanları taşır: `EventId`, `StreamId` (aggregate tipi + kimliği),
`StreamSeq` (akış içinde artan sıra), `EventType`, `SchemaVersion`, `OccurredAt`, `BoxId`,
`TenantId`, `OrganizationUnitId`, `ActorUserId`, `TerminalId`, `CausationId`, `PayloadHash`.
`ActorUserId`, `TerminalId` ve `CausationId` boş olabilir; diğerleri boş olamaz.

**R2 — Bütünlük özeti.** `PayloadHash` gövdeden üretilir. Aynı gövde her zaman aynı özeti verir;
gövdedeki herhangi bir değerin değişmesi özeti değiştirir. Kutu ve bulut özeti aynı kuralla
hesaplar. Özet zarfı kapsamaz; kiracı ve şube alanlarının doğruluğunu kutu kimliği kontrolü
sağlar (REST-352).

**R3 — Kutu bildiği her alanı yazar.** Gövdede kutunun modelindeki her alan bulunur; değeri `null`
olan alan da yazılır. Gövdede bir alanın hiç olmaması "kutu bu alanı tanımıyor" demektir.

**R4 — Varsayılan işareti.** Geliştirici bir alanın varsayılanını entity'nin model tanımında
işaretle tanımlar. İşaret veritabanı şemasını değiştirmez ve yeni bir migration gerektirmez.
Varsayılan için ayrı bir sınıf ya da liste yazılmaz.

**R5 — Okuma kararı.** Bulut bir olayı okurken şu sırayla karar verir:

1. Zarf eksik ya da bozuksa → kalıcı ret (neden: zarf).
2. `PayloadHash` gövdeyle tutmuyorsa → kalıcı ret (neden: bütünlük).
3. Olay tipini bulut tanımıyorsa → geçici ret.
4. Şema sürümü bulutun bildiği en yeni sürümden büyükse → geçici ret.
5. Şema sürümü destek penceresinin altındaysa (R8) → geçici ret.
6. Gövde yükselticilerle bugünkü sürüme çevrilir (R6).
7. Bugünkü modelde olup gövdede olmayan her alan için:
   - varsayılan işareti varsa → işaretteki değer yazılır;
   - işaret yoksa ve alan boş olabiliyorsa → `null` yazılır;
   - ikisi de değilse → olay *bekletilmeli*; karar eksik alanların adını taşır.
8. Hiçbiri olmadıysa → *uygulanabilir*; karar, varsayılan ya da `null` yazılan alanların adını taşır.

Owned çocuk satırlar aynı kuralla okunur. Gövdede olup bugünkü modelde olmayan alan yok sayılır.

**R6 — Yükseltici zinciri.** Bir olay tipi için `vN → vN+1` yükselticileri sırayla uygulanır,
gövde bugünkü sürüme gelene kadar. Yükseltici yalnız bir alanın adı, tipi ya da anlamı değiştiğinde
yazılır; yeni alan için yazılmaz (R5 adım 7 onu karşılar). Zincirde bir sürüm atlanmışsa (ör. v2 →
v3 yükselticisi yoksa) bunu bir test yakalar. Eksik zincir canlıya çıkarsa bulut yine açılır,
eksikliği log'a yazar ve o olay tipinin zincirden geçmesi gereken olaylarına geçici ret verir.

**R7 — Yukarı akan aggregate listesi.** Liste tek yerde tutulur ve ADR 0012'deki grupları içerir:
sipariş, kasa oturumu, iş günü, belge tipli envanter işlemleri (sayım, transfer, üretim, mal kabul,
tedarikçi iadesi) ve stok hareketleri. Her biri bir olay tipine karşılık gelir.

**R8 — Destek penceresi.** Bulut, her olay tipi için bildiği en yeni şema sürümü ve ondan önceki
iki sürümü okur (son 3 şema sürümü). Daha eski sürüm geçici retle bekler. Pencere kutunun
yazılım sürümüyle değil şema sürümüyle ölçülür: biçimi değiştirmeyen kutu sürümleri pencereyi
doldurmaz.

**R9 — Şema anlık görüntüsü.** Yukarı akan her aggregate'in EF şekli (sütun adı, tip, boş
olabilirlik, varsayılan işareti, owned çocuklar ve onların şekli) bir test dosyasında saklanır.
Şekil değiştiğinde test kırılır ve hangi alanın nasıl değiştiğini söyler. Geliştirici dosyayı
bilinçli olarak yeniler.

**R10 — Altın örnekler.** Her olay tipinin destek penceresindeki her şema sürümü için bir altın
örnek saklanır. Test her örneği R5'e göre okur ve kararın *uygulanabilir* olduğunu doğrular.

## Constraints & out of scope

- Kutuda olayın yakalanması ve outbox'a yazılması kapsam dışıdır (REST-351).
- Bulutta olayın kabul edildiği uç nokta, akış sırası, bekletme, idempotentlik, tablolara yansıtma
  ve mutabakat kaydı kapsam dışıdır (REST-352). Bu iş yalnız okuma kararını üretir; kararın
  uygulanması REST-352'dedir.
- Bugünkü replay yolu (komut outbox'ı, `SyncCommand`) değişmez.
- Gerçek bir entity alanına varsayılan işareti konmaz. İşaret ilk gerçek ihtiyaçta, o alanın işinde
  eklenir.
- Hiçbir olay tipinin şema sürümü 1'in üstüne çıkmaz; gerçek bir yükseltici yazılmaz. Zincir ve
  pencere test olay tipleriyle sınanır.
- `OrderLine.LineKey` kapsam dışıdır (REST-351).
- Tek şema ve tek migration seti kuralı korunur. Bu iş migration eklemez.
- Kanal sağlığı raporuna yeni alan eklenmez.

## Acceptance criteria

**Varsayılan işareti**
- [ ] AC-1 — Bir alana varsayılan işareti eklendikten sonra, migration aracı bekleyen bir model
  değişikliği bildirmez (boş migration oluşmaz).
- [ ] AC-2 — Varsayılan işareti konan alanın veritabanı sütununda varsayılan değer tanımı yoktur.
- [ ] AC-3 — Bulut işaretteki değeri entity modelinden okur; aynı alan için ikinci bir tanım yeri yoktur.

**Zarf ve bütünlük**
- [ ] AC-4 — Zarfın R1'deki her alanı serileştirilip geri okunduğunda değeri değişmez.
- [ ] AC-5a — `EventId` boş olan olay kalıcı ret (neden: zarf) alır.
- [ ] AC-5b — `StreamId` boş olan olay kalıcı ret (neden: zarf) alır.
- [ ] AC-5c — `TenantId` boş olan olay kalıcı ret (neden: zarf) alır.
- [ ] AC-5d — `StreamSeq` boş olan olay kalıcı ret (neden: zarf) alır.
- [ ] AC-5e — `EventType` boş olan olay kalıcı ret (neden: zarf) alır.
- [ ] AC-5f — `SchemaVersion` boş olan olay kalıcı ret (neden: zarf) alır.
- [ ] AC-5g — `OccurredAt` boş olan olay kalıcı ret (neden: zarf) alır.
- [ ] AC-5h — `BoxId` boş olan olay kalıcı ret (neden: zarf) alır.
- [ ] AC-5i — `OrganizationUnitId` boş olan olay kalıcı ret (neden: zarf) alır.
- [ ] AC-5j — `PayloadHash` boş olan olay kalıcı ret (neden: zarf) alır.
- [ ] AC-6 — Aynı gövde için kutu tarafında ve bulut tarafında hesaplanan `PayloadHash` aynıdır.
- [ ] AC-7 — Gövdede tek bir değeri değiştirilmiş olay kalıcı ret (neden: bütünlük) alır.
- [ ] AC-8 — Gövdede alanların sırası değişmiş ama değerleri aynı olan olay için özet değişmez.

**Okuma kararı**
- [ ] AC-9 — Bütün alanları bulunan bir olay *uygulanabilir* kararı alır ve kararda varsayılan
  yazılan alan yoktur.
- [ ] AC-10 — Varsayılan işaretli bir alanı eksik olan olay *uygulanabilir* kararı alır; alan
  işaretteki değeri taşır ve kararda o alanın adı vardır.
- [ ] AC-11 — İşaretsiz, boş olabilen bir alanı eksik olan olay *uygulanabilir* kararı alır; alan `null`
  taşır ve kararda o alanın adı vardır.
- [ ] AC-12 — İşaretsiz, boş olamayan bir alanı eksik olan olay *bekletilmeli* kararı alır; karar o
  alanın adını taşır.
- [ ] AC-13 — Gövdede değeri `null` olarak bulunan, işaretli bir alana varsayılan yazılmaz; alan `null`
  kalır. (Eksik alan ile `null` alan ayrı şeydir.)
- [ ] AC-14 — Owned çocuk satırında işaretsiz, boş olamayan bir alan eksikse olay *bekletilmeli*
  kararı alır.
- [ ] AC-15 — Gövdede olup bugünkü modelde olmayan bir alan kararı etkilemez.
- [ ] AC-16 — Bulutun tanımadığı olay tipi geçici ret alır.
- [ ] AC-17 — Şema sürümü bulutun bildiğinden büyük olan olay geçici ret alır.

**Yükseltici zinciri ve pencere** (test olay tipiyle; bugünkü sürüm v3)
- [ ] AC-18 — v1 gövde iki yükselticiden sırayla geçer ve v3 biçiminde okunur.
- [ ] AC-19 — v2 gövde yalnız v2 → v3 yükselticisinden geçer.
- [ ] AC-20 — Adı değişen bir alan, yükseltici sonrasında yeni adıyla ve eski değeriyle okunur.
- [ ] AC-21 — Bugünkü sürüm v4 iken v1 gövde geçici ret alır (pencere: v2, v3, v4).
- [ ] AC-22a — Zincirde bir yükseltici eksikse zincir testi kırılır; mesaj olay tipini ve eksik
  sürümü söyler.
- [ ] AC-22b — Zincirde bir yükseltici eksikken bulut açılır ve log'a olay tipini ve eksik sürümü yazar.
- [ ] AC-22c — Zincirde bir yükseltici eksikken, zincirin eksik halkasından geçmesi gereken olay
  geçici ret alır.
- [ ] AC-22d — Zincirde bir yükseltici eksikken, eksik halkadan geçmesi gerekmeyen olay (ör. bugünkü
  sürümdeki olay) *uygulanabilir* kararı alır.

**Liste, şema anlık görüntüsü, altın örnekler**
- [ ] AC-23 — Yukarı akan aggregate listesi R7'deki her grubu içerir ve her biri bir olay tipine
  karşılık gelir.
- [ ] AC-24 — Saklanan şema anlık görüntüsü bugünkü modelle eşleşir (test yeşil).
- [ ] AC-25 — Yukarı akan bir aggregate'e yeni bir alan eklendiğinde şema testi kırılır ve mesaj
  alanın adını söyler.
- [ ] AC-26 — Owned çocuktaki bir alanın tipi değiştiğinde şema testi kırılır ve mesaj alanın adını söyler.
- [ ] AC-27 — Listedeki her olay tipi için v1 altın örneği vardır ve *uygulanabilir* kararı alır.
- [ ] AC-28 — Listedeki bir olay tipinin altın örneği yoksa test kırılır.

**Değişmeyen davranış**
- [ ] AC-29 — Bugünkü replay testleri ve başlangıç paketi testleri değişmeden geçer.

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
