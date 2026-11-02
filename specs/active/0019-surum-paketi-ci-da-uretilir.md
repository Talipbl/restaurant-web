# Spec 0019 — Sürüm paketi CI'da üretilir; imza anahtarı GitHub secret'ında durur

- Status: In progress
- Approved by / on: Talip, 2026-10-28
- Mode: lite
- Plan: `specs/plans/0019-plan.md`
- Karar: `docs/decisions/0020`

## Intent
Proje sahibi, şube kutularına giden yazılımın bir geliştirici makinesinde değil, depodaki etiketlenmiş
koddan GitHub'da üretilmesini istiyor. İmza anahtarı hiçbir makinede düz dosya olarak durmamalı ve
buluta elle anahtar koyma adımı kalkmalı. Başarı: proje sahibi bir `v*` etiketi oluşturup iş akışını
başlatır, kurulum paketi Release'te hazır olur, buluta yüklenince başka bir işlem gerekmeden kabul edilir.
İmza anahtarı değişince kurulu kutulara elle gidilmez. Kök anahtar, imzalı anahtar listesi ve anahtar
iptali bu işe girmez (ADR 0020).

## Requirements
**Sürüm üretimi (CI)**
- R1 — Proje sahibi sürüm iş akışını yalnız elle başlatır; iş akışı yalnız `v<sürüm>` etiketinden ve
  etiketin girilen sürümle eşleştiği durumda paket üretir. Eşleşmezse derleme başlamadan durur.
- R2 — İş akışı web ve arayüz depolarını aynı adlı etiketten alır. Arayüz deposunda etiket yoksa durur.
- R3 — İş akışı paketi GitHub secret'ındaki üretim imza anahtarıyla imzalar; anahtar yalnız iş süresince
  geçici bir dosyada durur.
- R4 — İş akışı kurulum paketini ve özet dosyasını o etiketin GitHub Release'ine ekler.
- R5 — CI modunda sürüm hazırlığı anahtar üretmez, depoda açık yarısı olmayan bir anahtarla imzalamaz ve
  iki depodan birinin çalışma ağacı kirliyse durur.
- R6 — Özel anahtar hiçbir pakete, Release dosyasına ya da iş akışı günlüğüne girmez.

**Geliştirme**
- R7 — Geliştirme makinesinde sürüm hazırlığı bugünkü gibi geliştirme anahtarıyla çalışır.

**Bulut**
- R8 — Bulut, depodaki açık anahtarlarla imzalanmış paketi ek ayar olmadan kabul eder.
- R9 — Bulut, depoda olmayan bir anahtarla imzalanmış paketi reddeder; geliştirme ortamında ek bir anahtar
  klasörü tanımlıysa o klasördeki anahtarları da kabul eder.

**Anahtar değişimi**
- R10 — Her sürüm paketi depodaki bütün açık anahtarları taşır.
- R11 — Kutu bir güncellemeyi sağlıklı bitirdiğinde, paketin taşıdığı ve kendisinde olmayan açık anahtarları
  güvendiği anahtarlara ekler; var olan anahtar dosyasını değiştirmez ve hiçbir anahtarı silmez.
- R12 — Geri alınan ya da başarısız biten güncelleme kutuya anahtar eklemez.

**Belgeler**
- R13 — README, KUTU-REHBERI ve runbook sürüm yayınlamayı iş akışıyla anlatır; üretim anahtarının ilk
  kurulumu (secret, yedek) ve anahtar değişimi adım adım yazılıdır.

## Constraints & out of scope
- Kapsam dışı: kök anahtar, imzalı anahtar listesi, anahtar iptali, HSM, YubiKey (ADR 0020).
- Kapsam dışı: paketin buluta otomatik yüklenmesi; proje sahibi Release'ten indirip elle yükler.
- Kapsam dışı: GitHub'ın her çalıştırmada onay isteyen kuralı (private depoda planda bulunduğu doğrulanmadı).
- İş akışı otomatik tetiklenmez (ADR 0007).
- GitHub ayarları (ortam, secret, etiket kuralı, deploy key) proje sahibinin hesabında yapılır; ajan bunları
  yalnız proje sahibinin açık onayıyla `gh` ile yapar.
- Sahada kurulu kutu yok; mevcut `branchbox-20261028` çifti geliştirme anahtarı olarak kalır.

## Risk areas
| Area | Touched | Why |
|---|---|---|
| Kiracı/şube izolasyonu | Hayır | Sürüm kabı kiracıya bağlı değil; kiracı verisine dokunulmaz |
| Senkron/replikasyon | Hayır | Senkron kanallarına dokunulmaz |
| EF migration | Hayır | Şema değişmez |
| Auth/CSRF | Dolaylı | Sürüm imzası kutunun neyi yönetici yetkisiyle çalıştıracağını belirler; GitHub secret erişimi |
| Kutunun çevrimdışı çalışması | Dolaylı | Updater güncelleme sonunda anahtar klasörüne yazar; hata güncellemeyi bozmamalı |

## Acceptance criteria
**CI**
- [ ] AC-1 — `v<sürüm>` etiketinde başlatılan iş akışı, Release'e kurulum paketini ve `.sha256` dosyasını ekler; paket geliştirme bulutuna yüklenince kabul edilir.
- [ ] AC-2 — İş akışı bir daldan ya da girilen sürümle eşleşmeyen bir etiketten başlatılınca derleme başlamadan durur.
- [ ] AC-3 — Arayüz deposunda aynı adlı etiket yoksa iş akışı derleme başlamadan durur.
- [ ] AC-4 — CI modunda sürüm hazırlığı: anahtar yolu verilmemişse, anahtarın açık yarısı depoda yoksa ya da açık ve özel yarı çift değilse durur; hiçbir koşulda anahtar üretmez.
- [ ] AC-5 — CI modunda iki depodan birinin çalışma ağacı kirliyse sürüm hazırlığı durur.
- [ ] AC-6 — Release'teki kurulum paketinde ve iş akışı günlüğünde özel anahtar içeriği bulunmaz.

**Geliştirme**
- [ ] AC-7 — CI modu dışında sürüm hazırlığı, geliştirme anahtarıyla bugünkü gibi paket üretir.

**Bulut**
- [ ] AC-8 — Bulut, depodaki açık anahtarla imzalanmış paketi anahtar klasörü ayarı yapılmadan kabul eder.
- [ ] AC-9 — Ek anahtar klasörü tanımlı değilken bulut, depoda olmayan bir anahtarla imzalanmış paketi reddeder ve hiçbir şey saklamaz.
- [ ] AC-10 — Ek anahtar klasörü tanımlıyken bulut, o klasördeki anahtarla imzalanmış paketi kabul eder.

**Anahtar değişimi**
- [ ] AC-11 — Sürüm paketi, depodaki bütün açık anahtarları taşır.
- [ ] AC-12 — Sağlıklı biten güncellemeden sonra kutu, paketteki ve kendisinde olmayan açık anahtarları ekler; aynı adlı mevcut anahtar dosyası değişmez.
- [ ] AC-13 — Geri alınan güncellemeden sonra kutunun anahtar klasörü değişmez.
- [ ] AC-14 — Yeni anahtarı bir önceki güncellemeyle almış kutu, yeni anahtarla imzalanmış sonraki paketi kabul eder.

**Belgeler**
- [ ] AC-15 — README, KUTU-REHBERI ve runbook'ta sürüm yayınlama iş akışıyla anlatılır; buluta elle açık anahtar koyma adımı geçmez; üretim anahtarının ilk kurulumu ve anahtar değişimi runbook'ta adım adım yazılıdır.

## Definition of Done
- [ ] Every acceptance criterion mapped to proof (test or reproducible observation)
- [ ] `scripts/check` green
- [ ] Independent verification by QA done; every gap fixed or accepted by the human
- [ ] Docs / ADRs updated if behavior or architecture changed
- [ ] Learning pass only if a trigger occurred (`docs/conventions.md` "Öğrenme turu"); otherwise skip this line
- [ ] Spec moved to `specs/done/` in the same commit as the code (it becomes immutable there)

## Scorecard (fill at ship — honest numbers make the process improvable)
| Metric | Value |
|---|---|
| Spec revisions | |
| Fix rounds | |
| Review findings: real / noise | |
| Regressions introduced | |
| Bugs escaped to production | |
