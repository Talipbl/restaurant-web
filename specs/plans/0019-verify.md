# Doğrulama — 0019 Sürüm paketi CI'da üretilir

- Spec: `specs/active/0019-surum-paketi-ci-da-uretilir.md`
- Plan: `specs/plans/0019-plan.md`
- Tarih: 2026-11-02 (ara tablo: 1–7. adımlar; 8–9. adımlar GitHub kurulumunu bekliyor)
- İnceleme (review) kaydı: yok. Lite modda zorunlu değil.

## Test koşusu

```
./scripts/test device "FullyQualifiedName~HostBranchBoxRollout_Tests|FullyQualifiedName~HostBranchBoxInstallFile_Tests|FullyQualifiedName~BranchBoxRolloutAgent_Tests|FullyQualifiedName~HostBranchBoxRouteContract_Tests"
Başarılı!  - Başarısız:     0, Başarılı:    38, Atlanan:     0, Toplam:    38
./scripts/test updater "FullyQualifiedName~TrustedKeyImporterTests|FullyQualifiedName~PackageVerifierTests|FullyQualifiedName~UpdateCoordinatorTests"
Başarılı!  - Başarısız:     0, Başarılı:    43, Atlanan:     0, Toplam:    43
./scripts/check → CHECK GREEN (6 steps)
```

## Kriter ↔ kanıt

| Kabul kriteri | Kanıt | Durum |
|---|---|---|
| AC-1 — `v<sürüm>` etiketinde iş akışı Release'e paket ekler, paket buluta yüklenir | Henüz çalıştırılmadı (GitHub kurulumu gerekli) | **Açık** |
| AC-2 — Daldan ya da eşleşmeyen etiketten başlatma derleme öncesi durur | Henüz çalıştırılmadı | **Açık** |
| AC-3 — Arayüz etiketi yoksa derleme öncesi durur | Henüz çalıştırılmadı | **Açık** |
| AC-4 — CI modu kötü anahtar girdisinde durur, anahtar üretmez | Gözlem: `-Ci` ile anahtar yolu yok, açık yarı depoda yok, çift değil; üçünde `derleme başlamadı`, çıkış 1, `%LOCALAPPDATA%` yönlendirilmiş klasörde `Restaurant` oluşmadı | Doğrulandı |
| AC-5 — CI modu kirli ağaçta durur | Aynı gözlem: üç çalıştırmada da `Çalışma ağacı kirli` hatası | Doğrulandı (web deposu; arayüz deposu kolu çalıştırılmadı) |
| AC-6 — Release paketinde ve günlükte özel anahtar yok | Henüz çalıştırılmadı | **Açık** |
| AC-7 — CI dışı derleme geliştirme anahtarıyla çalışır | Gözlem: `build-installer.ps1 -Version 0.9.9`, çıkış 0, `branchbox-20261028` ile 185,9 MB paket | Doğrulandı |
| AC-8 — Bulut depodaki anahtarla imzalı paketi ayar yapmadan kabul eder | Kısmi gözlem: `etc/branchbox/keys/*.pem` derleme çıktısında `branchbox-keys/` altına kopyalanıyor. Gerçek yükleme yok | **Açık** |
| AC-9 — Depoda olmayan anahtar reddedilir, bir şey saklanmaz | Test `Package_Signed_With_Key_Outside_Repository_Should_Be_Rejected` (geçti) | Doğrulandı |
| AC-10 — Ek klasördeki anahtar kabul edilir | Test `Package_Signed_With_Extra_Directory_Key_Should_Be_Accepted` (geçti) | Doğrulandı |
| AC-11 — Sürüm paketi depodaki bütün açık anahtarları taşır | Kısmi gözlem: geliştirme paketinde `payload/trusted-keys/branchbox-20261028.pem`. CI yolu (`etc/branchbox/keys/`) çalıştırılmadı | **Açık** |
| AC-12 — Sağlıklı güncellemede eksik anahtar eklenir, mevcut dosya değişmez | Test `Should_Add_Missing_Keys_And_Keep_Existing` (geçti) | Doğrulandı |
| AC-13 — Geri alınan güncelleme anahtar eklemez | Test `Should_Not_Import_When_Update_Is_Not_Healthy` (`RolledBack`, `Activated`; geçti). `Program.ApplyAsync` içe aktarıcıyı yalnız koordinatör dönünce çağırır (diff okundu) | Doğrulandı |
| AC-14 — Yeni anahtarı almış kutu sonraki paketi kabul eder | Test `Imported_Key_Should_Verify_Next_Package` (geçti): anahtar eklenmeden red, eklendikten sonra kabul | Doğrulandı |
| AC-15 — Belgeler yeni akışı anlatır | README ve KUTU-REHBERI'de "SigningKeysPath klasörüne koyun" araması boş; runbook'ta §3.1 ve §3.2 var | Doğrulandı |

## Bulgular

1. **AC-1, 2, 3, 6, 8, 11 açık.** İş akışı hiç çalıştırılmadı. Bu dosya varsayılan dala girmeden GitHub'da çalıştırılamıyor.
2. **Anahtar değişimi canlı kutuda denenmedi.** AC-12–14 birim testiyle kanıtlı; updater'ın `config/update-keys`'e yazma yetkisi gerçek serviste sınanmadı (Varsayım: `LocalSystem`).
3. **AC-5'in arayüz deposu kolu çalıştırılmadı.** Aynı döngü iki depoyu da kontrol ediyor (diff okundu).
4. **CI'yı durduracak iki hata birleştirmeden sonra bulundu.** `ui/` klasörü temiz ağaç denetimini bozuyordu; runbook'taki `<` yönlendirmesi PowerShell'de çalışmıyordu. İkisi `spec-0019-ci-duzeltme` dalında düzeltildi (plan S-4); iş akışı hâlâ çalıştırılmadı.
