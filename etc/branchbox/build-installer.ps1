#Requires -Version 7.0
# Sürüm hazırlığı: kutu yazılımının bir sürümünü derler, imzalar ve GENEL kurulum paketini (zip) ile
# SHA-256 özet dosyasını üretir. Sürüm başına bir kez çalışır. Pakette şube bilgisi, enrollment token'ı
# ve özel anahtar bulunmaz; kutuya özel paketi host bulut ekranından indirir. Kullanım:
#
#   ./etc/branchbox/build-installer.ps1 -Version 1.8.0
#
# Aynı paket hem yeni kurulumda hem filo güncellemesinde kullanılır. Güncelleme sınırları
# (-MinimumCurrentVersion, -MaximumCurrentVersion, -RollbackSchemaVersions) build-package.ps1'e aynen
# aktarılır; sürüm paketi elle ayrıca üretilmez.
#
# Geliştirme: imza anahtar çifti %LOCALAPPDATA%\Restaurant\BranchBox\release-keys altındadır; yoksa
# ilk çalıştırmada new-signing-key.ps1 ile üretilir, varsa üzerine yazılmaz. Klasörde birden çok çift
# varsa -KeyId ile hangisinin kullanılacağı söylenir. Bu paketleri üretim bulutu tanımaz.
#
# Üretim (yalnız CI, spec 0019): -Ci -SigningKeyPath <özel anahtar dosyası> -KeyId <kimlik>. Açık yarı
# depodaki etc/branchbox/keys/<kimlik>.pem olmalıdır; anahtar üretilmez, kirli çalışma ağacında durulur.
# Göreli yollar depo köküne göredir.
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$MinimumCurrentVersion = "",
    [string]$MaximumCurrentVersion = "",
    [string[]]$RollbackSchemaVersions = @(),
    [string]$UiRepoPath = "../restaurant-web-ui",
    [string]$OutputDirectory = "artifacts/branchbox-installer",
    [Alias("SigningKeyId")][string]$KeyId = "",
    [switch]$Ci,
    [string]$SigningKeyPath = ""
)

$ErrorActionPreference = "Stop"
$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "../.."))
$kurulumKaynak = Join-Path $PSScriptRoot "installer"
. (Join-Path $kurulumKaynak "common.ps1")

$toplam = 4
$anahtarKlasoru = if ($env:LOCALAPPDATA) { Join-Path $env:LOCALAPPDATA "Restaurant\BranchBox\release-keys" } else { "" }
$depoAnahtarKlasoru = Join-Path $repositoryRoot "etc/branchbox/keys"

function Resolve-DepoYolu {
    param([string]$Yol)
    if ([System.IO.Path]::IsPathRooted($Yol)) { return [System.IO.Path]::GetFullPath($Yol) }
    return [System.IO.Path]::GetFullPath((Join-Path $repositoryRoot $Yol))
}

function Stop-Hazirlama {
    param([string[]]$Hatalar, [string]$Sonraki)
    foreach ($hata in $Hatalar) { Write-KurulumHata $hata }
    Write-KurulumSatiri ""
    Write-KurulumSatiri "Paket hazırlanmadı. $Sonraki" -Renk Red
    exit 1
}

# --- [1/4] Girdi ve anahtar doğrulama: derlemeden ÖNCE; yanlış bir girdi yüzünden dakikalarca derleme yapılmaz.
Write-KurulumAdimi -No 1 -Toplam $toplam -Baslik "Sürüm $Version ve imza anahtarı doğrulanıyor"

$hatalar = New-Object System.Collections.Generic.List[string]
$surumKalibi = '^\d+\.\d+\.\d+$'
$surum = $Version
if ($surum -notmatch $surumKalibi) { $hatalar.Add("-Version 'ana.ara.yama' biçiminde olmalıdır (ör. 1.5.0).") }
foreach ($sinir in @(@("MinimumCurrentVersion", $MinimumCurrentVersion), @("MaximumCurrentVersion", $MaximumCurrentVersion))) {
    if ($sinir[1] -and $sinir[1] -notmatch $surumKalibi) { $hatalar.Add("-$($sinir[0]) boş ya da 'ana.ara.yama' biçiminde olmalıdır.") }
}

if ($Ci) {
    # Üretim: anahtar dışarıdan (secret) gelir, açık yarısı depodadır; hiçbir koşulda anahtar üretilmez.
    $keyId = $KeyId
    $ozelAnahtarYolu = $SigningKeyPath
    $acikAnahtarYolu = if ($keyId) { Join-Path $depoAnahtarKlasoru "$keyId.pem" } else { "" }
    if (-not $keyId) { $hatalar.Add("-Ci ile -KeyId zorunludur.") }
    if (-not $ozelAnahtarYolu -or -not (Test-Path -LiteralPath $ozelAnahtarYolu -PathType Leaf)) {
        $hatalar.Add("-Ci ile -SigningKeyPath mevcut bir özel anahtar dosyası olmalıdır.")
    }
    if ($keyId -and -not (Test-Path -LiteralPath $acikAnahtarYolu -PathType Leaf)) {
        $hatalar.Add("Anahtarın açık yarısı depoda yok: etc/branchbox/keys/$keyId.pem")
    }
} else {
# Anahtar çifti: klasördeki <keyId>.private.pem + <keyId>.pem. Hiç yoksa üretilir; var olanın üzerine
# yazılmaz (kurulmuş kutular yalnız kendi paketleriyle gelen açık anahtarı tanır).
$ciftler = @()
if (Test-Path -LiteralPath $anahtarKlasoru -PathType Container) {
    $ciftler = @(Get-ChildItem -LiteralPath $anahtarKlasoru -Filter "*.private.pem" -File |
        ForEach-Object { $_.Name.Substring(0, $_.Name.Length - ".private.pem".Length) })
}

if ($KeyId) {
    $keyId = $KeyId
    if ($ciftler -notcontains $keyId) { $hatalar.Add("-KeyId '$keyId' için $anahtarKlasoru altında anahtar çifti yok.") }
} elseif ($ciftler.Count -gt 1) {
    $hatalar.Add("$anahtarKlasoru altında birden çok anahtar çifti var: $($ciftler -join ', '). Hangisinin kullanılacağını -KeyId ile verin.")
    $keyId = ""
} elseif ($ciftler.Count -eq 1) {
    $keyId = $ciftler[0]
} else {
    $keyId = "branchbox-" + (Get-Date -Format "yyyyMMdd")
    Write-KurulumSatiri "  Anahtar çifti yok; yenisi üretiliyor: $keyId"
    & (Join-Path $PSScriptRoot "new-signing-key.ps1") -KeyId $keyId -OutputDirectory $anahtarKlasoru | Out-Null
}

$ozelAnahtarYolu = if ($keyId) { Join-Path $anahtarKlasoru "$keyId.private.pem" } else { "" }
$acikAnahtarYolu = if ($keyId) { Join-Path $anahtarKlasoru "$keyId.pem" } else { "" }
if ($keyId -and -not (Test-Path -LiteralPath $acikAnahtarYolu -PathType Leaf)) {
    $hatalar.Add("Açık anahtar bulunamadı: $acikAnahtarYolu")
}
}

if ($hatalar.Count -eq 0) {
    # Açık anahtar gerçekten açık mı ve özel anahtarla çift mi? Yanlış eşleşme kutuda imza hatası
    # olarak ancak kurulumda görünürdü.
    $acikMetin = Get-Content -LiteralPath $acikAnahtarYolu -Raw
    if ($acikMetin -match "PRIVATE KEY") {
        $hatalar.Add("SigningKey:PublicKeyPath özel anahtar içeriyor; kutuya yalnız açık anahtar gider.")
    } else {
        $ozel = [System.Security.Cryptography.RSA]::Create()
        $acik = [System.Security.Cryptography.RSA]::Create()
        try {
            $ozel.ImportFromPem((Get-Content -LiteralPath $ozelAnahtarYolu -Raw))
            $acik.ImportFromPem($acikMetin)
            $ozelModulus = [Convert]::ToBase64String($ozel.ExportParameters($false).Modulus)
            $acikModulus = [Convert]::ToBase64String($acik.ExportParameters($false).Modulus)
            if ($ozelModulus -ne $acikModulus) { $hatalar.Add("Açık anahtar, özel anahtarın çifti değil.") }
        } catch {
            $hatalar.Add("İmza anahtarları okunamadı (RSA PEM bekleniyor).")
        } finally {
            $ozel.Dispose()
            $acik.Dispose()
        }
    }
}

$uiDeposu = Resolve-DepoYolu $UiRepoPath
if (-not (Test-Path -LiteralPath (Join-Path $uiDeposu "package.json") -PathType Leaf)) {
    $hatalar.Add("-UiRepoPath bulunamadı (package.json yok): $uiDeposu")
}
$ciktiKlasoru = Resolve-DepoYolu $OutputDirectory

if ($Ci) {
    # Paket bir etikete bağlı olmalı: commit edilmemiş kod imzalı pakete girmez.
    foreach ($depo in @($repositoryRoot, $uiDeposu)) {
        if (Test-Path -LiteralPath (Join-Path $depo ".git")) {
            $kirli = git -C $depo status --porcelain
            if ($kirli) { $hatalar.Add("Çalışma ağacı kirli: $depo. CI paketi yalnız temiz koddan üretilir.") }
        }
    }
}

$paketAdi = "BranchBox-Installer-$surum"
$zipYolu = if ($ciktiKlasoru) { Join-Path $ciktiKlasoru "$paketAdi.zip" } else { "" }
if ($zipYolu -and (Test-Path -LiteralPath $zipYolu)) {
    $hatalar.Add("Bu sürümün paketi zaten var: $zipYolu (sürümü artırın ya da eski paketi silin).")
}

if ($hatalar.Count -gt 0) {
    Stop-Hazirlama -Hatalar $hatalar.ToArray() -Sonraki "Girdiyi düzeltip komutu yeniden çalıştırın; derleme başlamadı."
}
Write-KurulumTamam "Sürüm $surum, imza anahtarı $keyId (açık/özel çifti doğrulandı)"

$calisma = Join-Path ([System.IO.Path]::GetTempPath()) ("branchbox-installer-" + [Guid]::NewGuid().ToString("N"))
$derlemeCiktisi = Join-Path $calisma "derleme"
$paketKoku = Join-Path $calisma $paketAdi
try {
    # --- [2/4] Sürüm paketi: sürüm üretim hattının aynısı (UI kutu build'i, self-contained yayın, imza).
    Write-KurulumAdimi -No 2 -Toplam $toplam -Baslik "Sürüm paketi derleniyor (UI, kutu, updater, bootstrapper, agent; birkaç dakika sürer)"
    $derlemeParametreleri = @{
        Version          = $surum
        PrivateKeyPath   = $ozelAnahtarYolu
        SigningKeyId     = $keyId
        UiRepoPath       = $uiDeposu
        OutputDirectory  = $derlemeCiktisi
    }
    if ($MinimumCurrentVersion) { $derlemeParametreleri.MinimumCurrentVersion = $MinimumCurrentVersion }
    if ($MaximumCurrentVersion) { $derlemeParametreleri.MaximumCurrentVersion = $MaximumCurrentVersion }
    if ($RollbackSchemaVersions.Count -gt 0) { $derlemeParametreleri.RollbackSchemaVersions = $RollbackSchemaVersions }
    # Kutunun güncellemeyle öğreneceği anahtarlar: üretimde depodakilerin hepsi (anahtar değişimi),
    # geliştirmede yalnız yerel açık anahtar.
    if ($Ci) {
        $derlemeParametreleri.TrustedKeysDirectory = $depoAnahtarKlasoru
    } else {
        $yerelAnahtarlar = Join-Path $calisma "trusted-keys"
        New-Item -ItemType Directory -Path $yerelAnahtarlar -Force | Out-Null
        Copy-Item -LiteralPath $acikAnahtarYolu -Destination $yerelAnahtarlar
        $derlemeParametreleri.TrustedKeysDirectory = $yerelAnahtarlar
    }
    & (Join-Path $PSScriptRoot "build-package.ps1") @derlemeParametreleri
    $surumPaketi = Join-Path $derlemeCiktisi "Restaurant.BranchBox-$surum-win-x64.zip"
    if (-not (Test-Path -LiteralPath $surumPaketi -PathType Leaf)) { throw "Sürüm paketi üretilmedi: $surumPaketi" }
    Write-KurulumTamam "Sürüm paketi imzalandı: $([System.IO.Path]::GetFileName($surumPaketi))"

    # --- [3/4] Kurulum paketinin yerleşimi.
    Write-KurulumAdimi -No 3 -Toplam $toplam -Baslik "Kurulum paketi oluşturuluyor"
    foreach ($klasor in @("package", "keys", "scripts")) {
        New-Item -ItemType Directory -Path (Join-Path $paketKoku $klasor) -Force | Out-Null
    }
    foreach ($dosya in @("INSTALL.cmd", "UNINSTALL.cmd", "README.txt", "branch-settings.template.json")) {
        Copy-Item -LiteralPath (Join-Path $kurulumKaynak $dosya) -Destination $paketKoku
    }
    Copy-Item -LiteralPath $surumPaketi -Destination (Join-Path $paketKoku "package")
    Copy-Item -LiteralPath (Join-Path $derlemeCiktisi "tools") -Destination $paketKoku -Recurse
    Copy-Item -LiteralPath $acikAnahtarYolu -Destination (Join-Path $paketKoku "keys")
    foreach ($betik in @((Join-Path $kurulumKaynak "install.ps1"), (Join-Path $kurulumKaynak "uninstall.ps1"),
            (Join-Path $kurulumKaynak "common.ps1"), (Join-Path $PSScriptRoot "install-service.ps1"),
            (Join-Path $PSScriptRoot "uninstall-service.ps1"))) {
        Copy-Item -LiteralPath $betik -Destination (Join-Path $paketKoku "scripts")
    }

    # Özel anahtar hiçbir koşulda pakete girmez (imzalı sürüm zip'inin içi dahil).
    $sizinti = @(Get-OzelAnahtarSizintisi -Kok $paketKoku)
    if ($sizinti.Count -gt 0) {
        throw "Pakette özel anahtar olabilecek dosya var: $($sizinti -join ', '). Paket oluşturulmadı."
    }

    $icerik = Get-PaketIcerigiSatirlari -Kok $paketKoku
    [System.IO.File]::WriteAllLines((Join-Path $paketKoku "package-contents.sha256"), [string[]]$icerik,
        [System.Text.UTF8Encoding]::new($false))
    Write-KurulumTamam "$(@($icerik).Count) dosya, özel anahtar yok, içerik listesi yazıldı"

    # --- [4/4] Zip ve özet.
    Write-KurulumAdimi -No 4 -Toplam $toplam -Baslik "Zip ve özet yazılıyor"
    New-Item -ItemType Directory -Path $ciktiKlasoru -Force | Out-Null
    # Zip'te üst klasör YOK: Explorer'ın "Tümünü ayıkla"sı zaten zip adıyla bir klasör önerir; üst
    # klasör olsaydı paket iki seviye iç içe açılırdı (VM testinde görüldü).
    [System.IO.Compression.ZipFile]::CreateFromDirectory($paketKoku, $zipYolu,
        [System.IO.Compression.CompressionLevel]::Optimal, $false)
    $zipOzeti = (Get-FileHash -LiteralPath $zipYolu -Algorithm SHA256).Hash.ToLowerInvariant()
    [System.IO.File]::WriteAllText("$zipYolu.sha256", "$zipOzeti  $paketAdi.zip`n", [System.Text.UTF8Encoding]::new($false))
    $boyut = [Math]::Round((Get-Item -LiteralPath $zipYolu).Length / 1MB, 1)
    Write-KurulumTamam "$zipYolu ($boyut MB)"
}
catch {
    if ($zipYolu -and (Test-Path -LiteralPath $zipYolu)) { Remove-Item -LiteralPath $zipYolu -Force }
    if ($zipYolu -and (Test-Path -LiteralPath "$zipYolu.sha256")) { Remove-Item -LiteralPath "$zipYolu.sha256" -Force }
    Stop-Hazirlama -Hatalar @($_.Exception.Message) -Sonraki "Hatayı düzeltip komutu yeniden çalıştırın; yarım paket bırakılmadı."
}
finally {
    if (Test-Path -LiteralPath $calisma) { Remove-Item -LiteralPath $calisma -Recurse -Force }
}

Write-KurulumSatiri ""
Write-KurulumSatiri "Kurulum paketi hazır." -Renk Green
Write-KurulumSatiri "  Paket : $zipYolu"
Write-KurulumSatiri "  Özet  : $zipOzeti"
Write-KurulumSatiri ""
Write-KurulumSatiri "  Açık anahtar : $acikAnahtarYolu"
Write-KurulumSatiri ""
Write-KurulumSatiri "Sonraki adım (bulutta):" -Renk Cyan
if (-not $Ci) {
    Write-KurulumSatiri "  0. Geliştirme paketi: üretim bulutu tanımaz. Geliştirme bulutunda BranchBox:Releases:ExtraSigningKeysPath bu açık anahtarın klasörünü göstermeli (özel anahtarı koymayın)."
}
Write-KurulumSatiri "  1. Host ekranında Sürümler > Yeni Sürüm Yükle ile $paketAdi.zip dosyasını yükleyin."
Write-KurulumSatiri "  2. Kutuya özel paketi Şube kutuları > kutu > Kurulum Paketini İndir ile alın."
