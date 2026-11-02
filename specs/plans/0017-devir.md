# 0017 devir — dilim E (adım 9–11) → VERIFY

**Durum (2026-10-23):** Planın 1–11. adımları bitti. Bilinen kırık test yok. Commit yok (iki depoda da).
`./scripts/check` kullanıcı isteğiyle D ve E dilimlerinde koşulmadı. Tam test koşusu (T2/T3) yeni kurala göre
koşulmadı (`docs/decisions/0016`); yalnız ilgili sınıflar koşuldu.

**Testler (son koşu, hepsi yeşil):**
- D dilimi: device `BranchBoxTerminalAddress_Tests|BranchBoxAppService_Tests|BranchBoxCertificate` 53/53; branchbox
  `BranchBoxHeartbeatChannels_Tests|BranchBoxCloudAgent_Tests|BranchBoxLanCertificateService_Tests|BranchBoxHeartbeatPayloadGuard` 29/29;
  branchbox `InstallerScript_Tests` 5/5.
- Arayüz (`restaurant-web-ui`, dal `REST-359`): `npx vitest run src/views/host/branch-boxes src/views/admin/branch-boxes src/api/services/devices`
  16/16 dosya; `npx tsc -p tsconfig.app.json --noEmit` 0 hata.

**Adım 9.** `KUTU-REHBERI.md` §6.2, §6.3, §6.5 (tek eylem, kendiliğinden aktivasyon, hazırlık kartı, iptal → Failed),
§7.1–§7.6, §11.1, §13; `modules/restaurant.sync/DEFINITION-SYNC.md` (plan her zaman, geri alma cümlesi kalktı);
ADR `docs/decisions/0018-tek-dugmeli-gecis-ve-tek-yol.md` (0014 dolu olduğu için 0018).

**Adım 10 (arayüz deposu).** `hostBranchBoxService`: `startCutover`, `downloadInstallFile`, `getReadiness`;
`prepareBootstrap`, `activate`, `issueEnrollmentToken` kalktı. `CutoverExecutionDrawer`: tek "Geçişi Başlat" (Ready'de
"Aktivasyonu Yeniden Dene"), aktivasyon hatası paneli, hazırlık kartı ve terminal adresi. `HostBranchBoxPortalView`:
Token düğmesi → Kurulum Dosyası; `EnrollmentTokenModal` ve testi silindi. `CutoverReadinessCard`: kutu kaydı, satışa açık
ürün, yetersiz stok uyarısı. Yeni `TerminalAddressPanel` (`qrcode.react` 4.2.0). `hostSettingsMetadata`: dört ayar
silindi. Yerelleştirme tr/en/ru: 23 yeni anahtar, `CutoverReadinessDesc` güncellendi.

**VM talimatı (AC-8, AC-11, AC-37; kullanıcı çalıştırır, kanıt geri getirilir):**
1. Geliştirme makinesi, PowerShell 7, depo kökü: `./etc/branchbox/build-installer.ps1 -Settings C:\secure\installer-settings.json`.
   Beklenen: `BranchBox-Installer-<sürüm>.zip`. Zip'i VM'e kopyalayın.
2. VM, PowerShell: `Set-Content -Path .\BranchBox-Installer-<sürüm>.zip -Stream Zone.Identifier -Value "[ZoneTransfer]`nZoneId=3"`,
   sonra zip'i Explorer'da "Tümünü ayıkla" ile açın (engel kaldırmadan).
3. Bulut host ekranı: Şube kutuları > test kutusu (`Pending`) > Kurulum Dosyası. İnen `branchbox-install.json`'ı VM'de
   `INSTALL.cmd`'nin yanına koyun; `branch-settings.json` KOYMAYIN.
4. VM: `INSTALL.cmd`'ye çift tıklayın. Beklenen: "KURULUM TAMAMLANDI", birkaç dakika içinde host ekranında kutu `Enrolled`.
   Kanıt: `install-<tarih>.log` (token değeri geçmemeli; `Select-String -Path .\install-*.log -Pattern '<token>'` boş) ve
   host ekranının görüntüsü. → AC-8, AC-37.
5. Aynı kutu için kurulum dosyasını yeniden indirip klasöre koyun, `INSTALL.cmd`'yi yeniden çalıştırın. Beklenen 4. adım
   satırı: "Kutunun bulut kimliği zaten var; kurulum dosyasındaki token kullanılmadı." ve host ekranında kutu kimliği aynı.
   Kanıt: yeni log. → AC-11.

**Onay bekleyen (plan dışı dosya, yalnız metin):** `build-installer.ps1:200-201`, `install-service.ps1:150-152` eski akışı
anlatıyor (kullanıcı "şimdilik bırak" dedi).

**Bekleyen bulgular:** B5–B12 önceki devir/planda. B13 — `DEFINITION-SYNC.md` "Replay'de plan yeniden çözülmez"
paragrafı hâlâ bayraklardan ve silinmiş replay korumasından söz ediyor. B14 — arayüzde kiracı `branchBoxService`
içinde kullanılmayan `prepareBootstrap`/`activate`/`createEnrollmentToken` kalıntıları var.
