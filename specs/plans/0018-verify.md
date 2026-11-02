# Doğrulama — 0018 Kutu kurulum paketi buluttan

- Spec: `specs/active/0018-kutu-kurulum-paketi-buluttan.md`
- Plan: `specs/plans/0018-plan.md` (sapmalar 1–6 onaylı)
- Tarih: 2026-10-28
- İnceleme (review) kaydı: yok. Lite modda zorunlu değil; bu tablo bağımsız bir incelemenin yerine geçmez.

## Test koşusu

Komut (yalnız bu işin eklediği ve değiştirdiği dört sınıf):

```
./scripts/test device "FullyQualifiedName~HostBranchBoxRollout_Tests|FullyQualifiedName~HostBranchBoxInstallFile_Tests|FullyQualifiedName~HostBranchBoxRouteContract_Tests|FullyQualifiedName~BranchBoxInstallPackageNaming_Tests"
```

Özet satırı:

```
Başarılı!  - Başarısız:     0, Başarılı:    34, Atlanan:     0, Toplam:    34, Süre: 21 s - Restaurant.Device.Tests.dll (net10.0)
TESTS GREEN (device)
```

`./scripts/check`: `CHECK GREEN (6 steps)`, 0 hata (BUILD sonunda; iki hata düzeltmesinden sonra
`Restaurant.Web` derlemesi 0 derleme hatası verdi, yalnız çalışan uygulamanın kilitlediği DLL kopyalanamadı).

## Kriter ↔ kanıt

| Kabul kriteri | Kanıt | Durum |
|---|---|---|
| AC-1 — Çift yokken yalnız sürüm numarasıyla çalışır, çifti sabit klasöre yazar, genel paketi üretir | Gözlem A (aşağıda): anahtar klasörü yokken `-Version` ile çalıştırma, `Anahtar çifti yok; yenisi üretiliyor: branchbox-20261028`, çıkış kodu 0, 185,9 MB paket. Gerçek ortamda aynı sonuç: 2026-10-28 `-Version 1.7.0`, `%LOCALAPPDATA%\Restaurant\BranchBox\release-keys` altında çift oluştu | Doğrulandı |
| AC-2 — Çift varken aynı çift kullanılır; açık anahtar aynı, değişiklik zamanı değişmez | Gözlem A: iki çalıştırma öncesi/sonrası iki dosyanın SHA-256 ve `LastWriteTime` değerleri aynı (`.pem` `85A11E9B…8902`, `13:12:03.2213747`). Gerçek ortamda ikinci çalıştırma yeni çift üretmedi (`[TAMAM] Sürüm 1.7.0, imza anahtarı branchbox-20261028`) | Doğrulandı |
| AC-3 — Genel ve kutu paketinde özel anahtar yok | Genel paket: betiğin iç zip dahil sızıntı taraması, `695 dosya, özel anahtar yok`. Kutu paketi (Gözlem C): `.pem` olarak yalnız `keys/branchbox-20261028.pem`, ilk satırı `-----BEGIN PUBLIC KEY-----`; iç sürüm zipi genel paketinkiyle bayt bayt aynı (SHA-256 `b58e0050…427b`) | Doğrulandı |
| AC-4 — Yüklenen genel paket iki sürüm listesinde görünür | Test `Installer_Package_Should_Register_Release_And_Be_Installable` (geçti). Gerçek ortam (Gözlem B): `Devices_BranchBoxReleases` satırı `1.7.0`, `Status=1`, `InstallerBlobName=1.7.0/installer-697c2664…99b9.zip` (betiğin bildirdiği özet), iki blob da saklı (79 728 133 ve 194 939 791 bayt) | Doğrulandı |
| AC-5 — İmzası ya da içerik listesi tutmayan paket reddedilir, hiçbir şey saklanmaz | Test `Invalid_Installer_Package_Should_Be_Rejected_Without_Storing` üç satır: değişmiş dosya, listede olmayan girdi, bilinmeyen imzacı (geçti). Test hata kodunu, boş sürüm listesini ve iki blobun yokluğunu ayrı ayrı sınar | Doğrulandı |
| AC-6 — Seçilen sürümün zipi; genel paketin bütün dosyaları + `INSTALL.cmd` yanında kurulum dosyası | Test `Install_Package_Should_Contain_Installer_Entries_And_Install_File` (geçti). Gerçek ortam (Gözlem C): ekrandan indirilen zipte 697 girdi; genel paketin 696 girdisi eksiksiz, fark yalnız kökte `branchbox-install.json`; kullanıcı zipin açıldığını bildirdi | Doğrulandı (bkz. Bulgu 1) |
| AC-7 — Geri çekilmiş sürüm listede yok, en yeni varsayılan | Test `Installable_Releases_Should_Exclude_Withdrawn_And_List_Newest_First` (geçti). Varsayılan seçim arayüzde: `InstallPackageModal.tsx` ilk öğeyi seçer; arayüz testi yok | Kısmen doğrulandı (bkz. Bulgu 3) |
| AC-8 — Kurulum paketli sürüm yokken zip üretilmez, host'a önce sürüm yüklemesi söylenir | Test `Install_Package_Should_Be_Refused_Without_Installable_Release` (geçti, hata kodu `InstallPackageReleaseUnavailable`). Arayüzdeki boş durum metni (`data-testid="install-package-empty"`) için arayüz testi yok | Kısmen doğrulandı (bkz. Bulgu 3) |
| AC-9 — İki ardışık indirmede yalnız ikinci token geçerli | Test `Install_Package_Should_Invalidate_Previous_Token` (geçti): birinci token `EnrollmentTokenExpired` ile reddedilir, ikincisiyle kutu `Enrolled` olur | Doğrulandı |
| AC-10 — `Enrolled`/`Active` kutunun kurulum dosyası token taşımaz | Test `Should_Not_Carry_Token_For_Enrolled_Box` dört satır; `installPackage: True` satırları kurulum paketi yolunu sınar (geçti) | Doğrulandı |
| AC-11 — `Revoked` kutuda indirme reddedilir | Test `Should_Reject_Download_For_Revoked_Box(installPackage: True)` (geçti) | Doğrulandı |
| AC-12 — İzinsiz host kullanıcısı ve kiracı kullanıcısı indiremez | Test `Should_Require_Credential_Permission_And_Disable_Auditing` üç metot (geçti); `HostBranchBoxRouteContract_Tests` iki yeni yolun host yüzeyinde (`api/host/...`) olduğunu sınar | Doğrulandı (bkz. Bulgu 2) |
| AC-13 — Zip adı kutu adı ve sürümü taşır; "Kadıköy Şube 1" → `Kadikoy-Sube-1`, yalnız ASCII | Test `Should_Produce_Ascii_File_Name_Part` beş satır (geçti). Gerçek ortam: "Bostancı Şube Kutusu" için inen dosya `BranchBox-Installer-Bostanci-Sube-Kutusu-1.7.0.zip` | Doğrulandı |
| AC-14 — Temiz VM'de zip açılır, ek dosya olmadan kurulur, kutu `Enrolled` görünür | Gözlem D (aşağıda): kutu zipiyle VM'de `KURULUM TAMAMLANDI`; kurulum dosyası, kutu kimliği ve imza VM'de doğrulandı; servisler çalışıyor. Ancak (1) VM'deki SQL varsayılan örnek (`MSSQLSERVER`) olduğu için `branch-settings.json` eklendi; (2) kutu buluta kaydolamadı: geliştirme bulutunun adresi (`yildiz-restoran.localhost`) VM'den çözülemiyor. Bulutta kutu `Pending`, `LastSeenAt` boş. Kullanıcı test ortamı hazırlığını durdurdu | **Açık** (kurulum geçti, `Enrolled` kanıtı yok) |
| AC-15 — Belgeler elle ayar dosyası ve elle anahtar üretimi anlatmaz | `grep -n "installer-settings\|new-signing-key" etc/branchbox/installer/README.txt KUTU-REHBERI.md README.md` → çıktı yok, çıkış kodu 1. Sapma 6'dan sonra: `git grep -n "build-package.ps1 -\|PrivateKeyPath" -- README.md KUTU-REHBERI.md etc/branchbox/REST-331-fleet-rollout-runbook.md` → çıktı yok, çıkış kodu 1 | Doğrulandı |

## Gözlemler

**A — Anahtar klasörü yönlendirilmiş iki çalıştırma** (`LOCALAPPDATA` scratchpad'e yönlendirildi;
kayıt: oturum scratchpad'i `obs.result.txt`, `obs/run1.log`, `obs/run2.log`):

```
== ONCE: anahtar klasoru var mi: False
run1 exit=0
branchbox-20261028.pem          2026-10-28T13:12:03.2213747+03:00  85A11E9B…8902
branchbox-20261028.private.pem  2026-10-28T13:12:03.2198833+03:00  858F1BAD…6480
run2 exit=0
branchbox-20261028.pem          2026-10-28T13:12:03.2213747+03:00  85A11E9B…8902
branchbox-20261028.private.pem  2026-10-28T13:12:03.2198833+03:00  858F1BAD…6480
```

**B — Buluttaki sürüm kaydı** (`sqlcmd -d RestaurantWeb`):

```
Version|Status|PublishedAt|InstallerBlobName|BlobName
1.7.0|1|2026-10-28 16:41:17|1.7.0/installer-697c2664…99b9.zip|1.7.0/b58e0050…427b.zip
AbpBlobs: 1.7.0/b58e0050…427b.zip 79728133 bayt; 1.7.0/installer-697c2664…99b9.zip 194939791 bayt
```

**C — İndirilen kutu zipi** (`~/Downloads/BranchBox-Installer-Bostanci-Sube-Kutusu-1.7.0.zip`, 195 931 710 bayt):

```
genel paket girdileri: 696   kutu zipi girdileri: 697
diff: > branchbox-install.json
iç sürüm zipi SHA-256: genel = kutu = b58e0050…427b
branchbox-install.json: boxName "Bostancı Şube Kutusu", enrollmentToken dolu (Pending kutu), bitiş 2026-10-29T19:54
```

**D — VM kurulumu** (`DESKTOP-641PH1E`, 2026-10-28; loglar kullanıcının masaüstünde):

```
install-20261028-205215.log  genel paket götürüldü → [HATA] Kurulum dosyası yok (beklenen davranış)
install-20261028-205413.log  kutu zipi → [HATA] SQL Server'a bağlanılamadı (.\SQLEXPRESS yok, error 26)
install-20261028-210336.log  kutu zipi + branch-settings.json (Server=.) →
  [TAMAM] Kurulum dosyası: kutu 'Bostancı Şube Kutusu' (84cd89fb-…)
  [TAMAM] Sürüm paketi imzası: Paket doğrulandı: restaurant-branchbox 1.7.0 (branchbox-20261028)
  [TAMAM] Token kutuya konuldu; kurulum dosyasındaki kopyası silindi.
  [TAMAM] Servis çalışıyor: Restaurant BranchBox / Restaurant BranchBox UpdateAgent
  [TAMAM] Sağlık ucu: Degraded
  KURULUM TAMAMLANDI.
Bulut (sqlcmd): Devices_BranchBoxes 84cd89fb-… Status=1 (Pending), LastSeenAt=NULL
```

## Bulgular

1. **Öneri: kurulum paketi ucunun HTTP yanıtını sınayan bir test eklensin; ayrı iş olarak.**
   BUILD'de iki gerçek hata otomatik testlerden geçti ve geliştirme ortamında elle bulundu:
   blob sağlayıcısı yapılandırması (test modülü sağlayıcıyı her kaba ayrıca atadığı için) ve
   zip yerine JSON dönen uç (testler uygulama servisini doğrudan çağırdığı için). İkisi de düzeltildi
   ve Gözlem B ile C ile doğrulandı. Ancak gerileme olursa bunu yakalayan otomatik test yok.
2. **AC-12 testi davranışı değil yapılandırmayı sınar.** İzin testi metotlardaki öznitelikleri okur;
   izinsiz bir kullanıcının gerçek isteğinin reddedildiğini sınamaz. Projenin mevcut deseni budur;
   yetki sistemi ABP'nin sınanmış katmanıdır. Öneri: kabul.
3. **AC-7 ve AC-8'in arayüz kısmı testsiz.** Varsayılan sürüm seçimi ve boş durum metni yalnız koddan
   okundu; arayüz testi yok, ekran görüntüsü alınmadı. Kullanıcı pencerenin `1.7.0` ile açıldığını ve
   indirmenin çalıştığını kullandı (Kullanıcı beyanı). Öneri: kabul ya da boş durum için tek bir
   arayüz testi.
4. **AC-14 açık: kayıt adımı test ortamında sınanamadı.** Kurulum VM'de tamamlandı, ama geliştirme
   bulutu VM'den `*.localhost` adıyla erişilemediği için kutu `Enrolled` olmadı. Bu, ürünün değil test
   ortamının engeli; sahada bulut public DNS ve gerçek sertifikayla erişilir. Öneri: AC-14'ün kayıt
   kısmı, buluta ağdan erişilebilen bir test ortamı kurulunca kapatılsın; SHIP'te açık boşluk olarak
   kabul edilsin.
5. **Öneri: kurulum varsayılan SQL örneğini kendisi bulsun; ayrı iş.** `.\SQLEXPRESS` yokken çalışan
   varsayılan örnek (`MSSQLSERVER`) için kullanıcı `branch-settings.json` yazmak zorunda kaldı.
6. **Öneri: genel paketin adı kutu zipinden ayırt edilsin; ayrı iş.** `BranchBox-Installer-1.7.0` ile
   `BranchBox-Installer-<kutu>-1.7.0` karıştırıldı; VM'e önce genel paket götürüldü.

## SHIP kararı

Talip, 2026-10-28: 0018 onaylandı ve kapatıldı. AC-14'ün kayıt kısmı (`Enrolled`) açık boşluk olarak
kabul edildi; kurulum VM'de tamamlandı, kayıt geliştirme bulutuna VM'den erişilemediği için sınanamadı.
Bulgu 2 ve 3 kabul edildi. Bulgu 1, 5 ve 6 ayrı iş olarak bekleyen listesine gider.
