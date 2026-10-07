#Requires -Version 7.0
# Kutu kurulum paketini hazırlar (Aşama 1). Tek girdi: installer-settings.template.json'dan doldurulan
# ayar dosyası. Çıktı: sürüm başına tek, GENEL kurulum paketi (zip) ve SHA-256 özet dosyası. Pakette
# şube bilgisi, enrollment token'ı ve özel anahtar bulunmaz. Kullanım:
#
#   ./etc/branchbox/build-installer.ps1 -Settings C:\secure\installer-settings.json
#
# Ayar dosyasındaki göreli yollar depo köküne göredir.
param(
    [Parameter(Mandatory = $true)][string]$Settings
)

$ErrorActionPreference = "Stop"
$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "../.."))
$kurulumKaynak = Join-Path $PSScriptRoot "installer"
. (Join-Path $kurulumKaynak "common.ps1")

$toplam = 4
$Ayar = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Settings)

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

# --- [1/4] Ayar doğrulama: derlemeden ÖNCE; yanlış bir alan yüzünden dakikalarca derleme yapılmaz.
Write-KurulumAdimi -No 1 -Toplam $toplam -Baslik "Paket ayarı doğrulanıyor: $Ayar"
if (-not (Test-Path -LiteralPath $Ayar -PathType Leaf)) {
    Stop-Hazirlama -Hatalar @("Ayar dosyası bulunamadı: $Ayar") `
        -Sonraki "Şablonu kopyalayıp doldurun: Copy-Item ./etc/branchbox/installer-settings.template.json C:\secure\installer-settings.json"
}

$ham = Get-Content -LiteralPath $Ayar -Raw -Encoding UTF8
try {
    $paketAyari = $ham | ConvertFrom-Json
} catch {
    Stop-Hazirlama -Hatalar @("Ayar dosyası geçerli JSON değil. Yollarda ters bölü iki kez yazılır: C:\\secure\\anahtar.pem") `
        -Sonraki "Dosyayı düzeltip komutu yeniden çalıştırın."
}

$hatalar = New-Object System.Collections.Generic.List[string]
foreach ($yerTutucu in @([regex]::Matches($ham, "<[^>]+>") | ForEach-Object { $_.Value } | Select-Object -Unique)) {
    $hatalar.Add("Doldurulmamış yer tutucu: $yerTutucu")
}

$surumKalibi = '^\d+\.\d+\.\d+$'
$surum = [string]$paketAyari.Version
if ($surum -notmatch $surumKalibi) { $hatalar.Add("Version 'ana.ara.yama' biçiminde olmalıdır (ör. 1.5.0).") }
foreach ($ad in @("MinimumCurrentVersion", "MaximumCurrentVersion")) {
    $deger = [string]$paketAyari.$ad
    if ($deger -and $deger -notmatch $surumKalibi) { $hatalar.Add("$ad boş ya da 'ana.ara.yama' biçiminde olmalıdır.") }
}

$anahtar = $paketAyari.SigningKey
$keyId = [string]$anahtar.KeyId
# SigningKeyStore ile aynı kural: keyId bir dosya adıdır.
if ($keyId -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$') { $hatalar.Add("SigningKey:KeyId geçersiz (harf/rakam, '.', '_', '-'; en çok 64 karakter).") }

$ozelAnahtarYolu = if ($anahtar.PrivateKeyPath) { Resolve-DepoYolu ([string]$anahtar.PrivateKeyPath) } else { "" }
$acikAnahtarYolu = if ($anahtar.PublicKeyPath) { Resolve-DepoYolu ([string]$anahtar.PublicKeyPath) } else { "" }
if (-not $ozelAnahtarYolu -or -not (Test-Path -LiteralPath $ozelAnahtarYolu -PathType Leaf)) {
    $hatalar.Add("SigningKey:PrivateKeyPath bulunamadı.")
}
if (-not $acikAnahtarYolu -or -not (Test-Path -LiteralPath $acikAnahtarYolu -PathType Leaf)) {
    $hatalar.Add("SigningKey:PublicKeyPath bulunamadı.")
} elseif ([System.IO.Path]::GetFileName($acikAnahtarYolu) -ne "$keyId.pem") {
    # Kutu anahtarı manifestteki signingKeyId adıyla arar (config/update-keys/<keyId>.pem).
    $hatalar.Add("SigningKey:PublicKeyPath dosyasının adı '$keyId.pem' olmalıdır.")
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

$uiDeposu = Resolve-DepoYolu ([string]$paketAyari.UiRepoPath)
if (-not (Test-Path -LiteralPath (Join-Path $uiDeposu "package.json") -PathType Leaf)) {
    $hatalar.Add("UiRepoPath bulunamadı (package.json yok): $uiDeposu")
}
$ciktiKlasoru = if ($paketAyari.OutputDirectory) { Resolve-DepoYolu ([string]$paketAyari.OutputDirectory) } else { "" }
if (-not $ciktiKlasoru) { $hatalar.Add("OutputDirectory zorunludur.") }

$paketAdi = "BranchBox-Installer-$surum"
$zipYolu = if ($ciktiKlasoru) { Join-Path $ciktiKlasoru "$paketAdi.zip" } else { "" }
if ($zipYolu -and (Test-Path -LiteralPath $zipYolu)) {
    $hatalar.Add("Bu sürümün paketi zaten var: $zipYolu (sürümü artırın ya da eski paketi silin).")
}

if ($hatalar.Count -gt 0) {
    Stop-Hazirlama -Hatalar $hatalar.ToArray() -Sonraki "Ayar dosyasını düzeltip komutu yeniden çalıştırın; derleme başlamadı."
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
    if ($paketAyari.MinimumCurrentVersion) { $derlemeParametreleri.MinimumCurrentVersion = [string]$paketAyari.MinimumCurrentVersion }
    if ($paketAyari.MaximumCurrentVersion) { $derlemeParametreleri.MaximumCurrentVersion = [string]$paketAyari.MaximumCurrentVersion }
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
Write-KurulumSatiri "Sonraki adım (kutuda):" -Renk Cyan
Write-KurulumSatiri "  1. $paketAdi.zip ve $paketAdi.zip.sha256 dosyalarını kutuya taşıyın."
Write-KurulumSatiri "  2. Kutuda özeti karşılaştırın: (Get-FileHash .\$paketAdi.zip).Hash  ->  $zipOzeti"
Write-KurulumSatiri "  3. Zip'i açın (sağ tık > Tümünü ayıkla); paket, zip'le aynı adlı klasöre açılır."
Write-KurulumSatiri "  4. branch-settings.template.json dosyasını branch-settings.json adıyla kopyalayıp doldurun."
Write-KurulumSatiri "     Token varsa aynı klasöre enrollment-token.txt adıyla koyun."
Write-KurulumSatiri "  5. INSTALL.cmd dosyasına çift tıklayın."
