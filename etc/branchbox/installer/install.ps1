#Requires -Version 5.1
# Kutu kurulumu (Aşama 2). INSTALL.cmd çift tıkla bu betiği çalıştırır; parametre almaz. Kutunun
# kimliği paket klasöründeki kurulum dosyasından (bulut host ekranından indirilen branchbox-install.json)
# gelir. branch-settings.json isteğe bağlıdır: yalnız kurulum klasörü, LAN portu ve SQL bağlantısı için.
# Windows PowerShell 5.1 ile çalışır: dosya UTF-8 BOM'lu kalmalıdır.

$ErrorActionPreference = "Stop"
$paketKoku = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot "common.ps1")

$toplam = 6
$subeAyarYolu = Join-Path $paketKoku "branch-settings.json"
$servisAdi = "Restaurant BranchBox"
$agentServisAdi = "Restaurant BranchBox UpdateAgent"
$guvenlikDuvariKurali = "RestaurantBranchBox-Https"

# Kopyalanan dosyalardaki "başka bilgisayardan geldi" işareti, yönetici penceresi açılmadan kaldırılır;
# yoksa yeniden açılan INSTALL.cmd ve exe'ler engellenebilir. Makinenin çalıştırma ilkesi DEĞİŞMEZ:
# izin yalnız bu süreç için (INSTALL.cmd -> Bypass).
Get-ChildItem -LiteralPath $paketKoku -Recurse -File | Unblock-File

# Yönetici değilse INSTALL.cmd yönetici olarak yeniden açılır; kurulum o pencerede sürer.
if (-not (Test-KurulumYonetici)) {
    Write-Host "Kurulum yönetici yetkisi ister. Windows izin penceresi açılıyor..."
    try {
        Start-Process -FilePath (Join-Path $paketKoku "INSTALL.cmd") -Verb RunAs | Out-Null
        Write-Host "Kurulum yönetici penceresinde devam ediyor; bu pencereyi kapatabilirsiniz."
        exit 0
    } catch {
        Write-Host ""
        Write-Host "[HATA] Yönetici izni verilmedi; kurulum başlamadı, sistemde değişiklik yapılmadı." -ForegroundColor Red
        Write-Host "Sonraki adım: INSTALL.cmd'yi yeniden çalıştırıp izin penceresinde 'Evet'i seçin" -ForegroundColor Red
        Write-Host "(yerel yönetici hesabının parolası gerekebilir)." -ForegroundColor Red
        exit 5
    }
}

Set-KurulumLog -Yol (Join-Path $paketKoku ("install-{0}.log" -f (Get-Date -Format "yyyyMMdd-HHmmss")))
Write-KurulumSatiri "Restaurant BranchBox kurulumu - $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') - $env:COMPUTERNAME"
Write-KurulumSatiri "Paket: $paketKoku"

function Stop-Kurulum {
    param([string]$Neden, [string[]]$Yapilacaklar, [switch]$SistemDegismedi)
    Write-KurulumSatiri ""
    Write-KurulumSatiri "KURULUM TAMAMLANMADI: $Neden" -Renk Red
    if ($SistemDegismedi) { Write-KurulumSatiri "Sistemde hiçbir değişiklik yapılmadı." -Renk Red }
    if ($Yapilacaklar) {
        Write-KurulumSatiri ""
        Write-KurulumSatiri "Sonraki adım:" -Renk Cyan
        foreach ($satir in $Yapilacaklar) { Write-KurulumSatiri "  $satir" }
    }
    Write-KurulumSatiri ""
    Write-KurulumSatiri "Log: $script:KurulumLogYolu"
    # 2 = betik çalıştı ve sebebi kendisi anlattı; INSTALL.cmd bu kodda ek açıklama basmaz.
    exit 2
}

# ---------------------------------------------------------------------------------------------
# [1/6] Ön kontrol: sisteme dokunmaz; bütün maddeleri toplayıp birlikte gösterir.
# ---------------------------------------------------------------------------------------------
Write-KurulumAdimi -No 1 -Toplam $toplam -Baslik "Ön kontrol (sistemde değişiklik yapılmaz)"
$durdurucu = 0
function Add-OnKontrolHatasi { param([string]$Metin) Write-KurulumHata $Metin; $script:durdurucu++ }

Write-KurulumTamam "Yönetici yetkisi"
if ([Environment]::Is64BitOperatingSystem) { Write-KurulumTamam "64 bit Windows" } else { Add-OnKontrolHatasi "Paket win-x64 içindir; bu Windows 64 bit değil." }

$subeAyari = $null
$kurulumKlasoru = $null
$lanPortu = 0
$baglantiDizesi = $null
$kurulumDosyasiYolu = $null
$kurulumDosyasi = $null
$kurulumTokeni = $null

$bulunan = Find-KurulumDosyasi -Klasor $paketKoku
if ($bulunan.Hata) {
    Add-OnKontrolHatasi $bulunan.Hata
} elseif ($bulunan.Yol) {
    $okunan = Read-KurulumDosyasi -Yol $bulunan.Yol
    if ($okunan.Hatalar.Count -eq 0) {
        $kurulumDosyasiYolu = $bulunan.Yol
        $kurulumDosyasi = $okunan.Dosya
        Write-KurulumDosyasiOzeti -Dosya $kurulumDosyasi
        if (-not [string]::IsNullOrWhiteSpace([string]$kurulumDosyasi.enrollmentToken)) {
            $kurulumTokeni = [string]$kurulumDosyasi.enrollmentToken
        }
    } else {
        foreach ($hata in $okunan.Hatalar) { Add-OnKontrolHatasi $hata }
    }
}

# Şube ayar dosyası isteğe bağlıdır; yoksa şablonun varsayılanları kullanılır.
$ham = ""
if (Test-Path -LiteralPath $subeAyarYolu -PathType Leaf) {
    $ham = Get-Content -LiteralPath $subeAyarYolu -Raw -Encoding UTF8
    try {
        $subeAyari = $ham | ConvertFrom-Json
    } catch {
        # İstisna metni GÖSTERİLMEZ: Windows PowerShell 5.1 bu hatada JSON'un tamamını (bağlantı dizesi
        # ve parolası dahil) mesaja koyar.
        $subeAyari = $null
        Add-OnKontrolHatasi "branch-settings.json geçerli JSON değil. Sık sebep: yolda tek ters bölü (C:\\ProgramData yazılmalı), eksik virgül ya da tırnak."
    }
} else {
    $subeAyari = Get-SubeAyarVarsayilanlari
    Write-KurulumBilgi "branch-settings.json yok; varsayılan kurulum klasörü, LAN portu ve SQL bağlantısı kullanılır."
}

if ($subeAyari -and -not $bulunan.Hata -and ($null -eq $bulunan.Yol -or $kurulumDosyasi)) {
    $kimlik = Resolve-KurulumKimligi -KurulumDosyasi $kurulumDosyasi -SubeAyari $subeAyari
    foreach ($hata in $kimlik.Hatalar) { Add-OnKontrolHatasi $hata }
    if ($kimlik.Hatalar.Count -eq 0) {
        Set-SubeAyariKimligi -SubeAyari $subeAyari -Kimlik $kimlik.Kimlik
        $ayarHatalari = Get-SubeAyarHatalari -Ham $ham -Ayar $subeAyari
        if ($ayarHatalari.Count -eq 0) {
            $kurulumKlasoru = [string]$subeAyari.Installation.InstallRoot
            $lanPortu = [int]$subeAyari.Installation.LanPort
            $baglantiDizesi = [string]$subeAyari.ConnectionStrings.Default
            Write-KurulumTamam ("Kutu kimliği: kiracı {0}, şube {1}, kutu {2}" -f $subeAyari.BranchBox.TenantId,
                $subeAyari.BranchBox.OrganizationUnitId, $subeAyari.BranchBox.BoxId)
            Write-KurulumBilgi "Kurulum klasörü $kurulumKlasoru, LAN portu $lanPortu"
        } else {
            foreach ($hata in $ayarHatalari) { Add-OnKontrolHatasi "Kutu ayarı: $hata" }
        }
    }
}

$butunlukHatalari = Get-PaketButunlukHatalari -Kok $paketKoku -ListeYolu (Join-Path $paketKoku "package-contents.sha256")
if ($butunlukHatalari.Count -eq 0) {
    Write-KurulumTamam "Paket dosyaları bütün"
    $updater = Join-Path $paketKoku "tools\updater\Restaurant.BranchBox.Updater.exe"
    $surumPaketi = @(Get-ChildItem -LiteralPath (Join-Path $paketKoku "package") -Filter "Restaurant.BranchBox-*.zip")
    $imzaAnahtari = @(Get-ChildItem -LiteralPath (Join-Path $paketKoku "keys") -Filter "*.pem")
    if ($surumPaketi.Count -ne 1 -or $imzaAnahtari.Count -ne 1) {
        Add-OnKontrolHatasi "Pakette tek bir sürüm paketi ve tek bir açık anahtar olmalı."
    } else {
        $surumPaketi = $surumPaketi[0].FullName
        $imzaAnahtari = $imzaAnahtari[0].FullName
        $dogrulama = & $updater verify --package $surumPaketi --keys (Join-Path $paketKoku "keys") 2>&1
        if ($LASTEXITCODE -eq 0) {
            Write-KurulumTamam ("Sürüm paketi imzası: " + (@($dogrulama) -join " "))
        } else {
            Add-OnKontrolHatasi ("Sürüm paketi imzası doğrulanamadı: " + (@($dogrulama) -join " "))
        }
    }
} else {
    foreach ($hata in $butunlukHatalari) { Add-OnKontrolHatasi "Paket: $hata" }
    Write-KurulumBilgi "Paket yolda bozulmuş olabilir: zip'i yeniden kopyalayıp özetini karşılaştırın ve yeniden açın."
}

if ($baglantiDizesi) {
    # Sınanan, kurulumda ETKİN olacak dizedir (motorla aynı ilke): kurulu bir ayar varsa motor onu
    # korur ve kullanır; şube ayarındaki dize o durumda hiç kullanılmaz ve kurulumu durdurmamalıdır.
    $kuruluAyar = Join-Path $kurulumKlasoru "config\appsettings.json"
    $kaynak = "branch-settings.json"
    if (Test-Path -LiteralPath $kuruluAyar) {
        try {
            $kuruluDize = [string](Get-Content -LiteralPath $kuruluAyar -Raw -Encoding UTF8 | ConvertFrom-Json).ConnectionStrings.Default
            if ($kuruluDize) { $baglantiDizesi = $kuruluDize; $kaynak = "kurulu ayar" }
        } catch {
            # Metin gösterilmez (5.1 JSON hatasında içeriği basar); kurulu ayar motor tarafından da doğrulanır.
            Write-KurulumUyari "Kurulu ayar okunamadı; SQL bağlantısı branch-settings.json'daki dizeyle sınanıyor."
        }
    }
    Write-KurulumBilgi ((Get-BaglantiOzeti -BaglantiDizesi $baglantiDizesi) + " ($kaynak)")
    $sql = Get-SqlOnKontrolSonucu -BaglantiDizesi $baglantiDizesi
    if ($sql.Hata) {
        Add-OnKontrolHatasi "SQL Server'a bağlanılamadı: $($sql.Hata)"
        Write-KurulumBilgi "SQL Server servisinin çalıştığını ve sunucu adını kontrol edin: Get-Service MSSQL*"
    } elseif (-not $sql.WindowsKimligi) {
        Write-KurulumTamam "SQL Server'a bağlanıldı (SQL kimliği)"
        Write-KurulumUyari "SQL kimliğiyle kurulumda servis login'leri oluşturulmaz; login'in yetkileri kurulumu yapanın sorumluluğundadır."
    } elseif ($sql.Sysadmin) {
        Write-KurulumTamam "SQL Server'a bağlanıldı; kurulumu yapan hesap sysadmin"
    } else {
        Add-OnKontrolHatasi "Kurulumu yapan hesap ($env:USERDOMAIN\$env:USERNAME) SQL Server'da sysadmin değil. SQL Express'i kuran hesapla kurun ya da bu hesaba sysadmin verin."
    }
}

# Uyarılar: kurulumu durdurmaz.
$genelProfiller = @(Get-NetConnectionProfile -ErrorAction SilentlyContinue | Where-Object { $_.NetworkCategory -eq "Public" })
if ($genelProfiller.Count -gt 0) {
    $adlar = ($genelProfiller | ForEach-Object { $_.InterfaceAlias }) -join ", "
    Write-KurulumUyari "Ağ profili 'Genel': $adlar. Terminaller kutuya bağlanamaz. Şube ağıysa düzeltmek için:"
    foreach ($profil in $genelProfiller) {
        Write-KurulumBilgi "Set-NetConnectionProfile -InterfaceAlias '$($profil.InterfaceAlias)' -NetworkCategory Private"
    }
} else {
    Write-KurulumTamam "Ağ profili Özel/Etki alanı"
}

if ($kurulumKlasoru) {
    $surucu = [System.IO.Path]::GetPathRoot($kurulumKlasoru).TrimEnd('\')
    try {
        $bitlocker = Get-BitLockerVolume -MountPoint $surucu -ErrorAction Stop
        if ($bitlocker.ProtectionStatus -eq "On") {
            Write-KurulumTamam "BitLocker açık ($surucu)"
        } else {
            Write-KurulumUyari "BitLocker $surucu sürücüsünde kapalı. Kutu müşteri ve satış verisi taşır; şifrelemeyi açın: manage-bde -on $surucu"
        }
    } catch {
        Write-KurulumUyari "BitLocker durumu okunamadı ($surucu). Elle kontrol edin: manage-bde -status $surucu"
    }
}

$kuruluAyarYolu = $null
$yeniAppSettings = $null
if ($subeAyari -and $kurulumKlasoru) {
    $yeniAppSettings = ConvertTo-BranchBoxAppSettingsJson -SubeAyari $subeAyari
    $kuruluAyarYolu = Join-Path $kurulumKlasoru "config\appsettings.json"
    if (Test-Path -LiteralPath $kuruluAyarYolu) {
        Write-KurulumBilgi "Bu makinede kurulu bir kutu var; yeniden kurulum yapılacak (kimlik ve veriler korunur)."
        # Kurulu ayar bilerek korunur (R-16). Uyarı farklı alanların ADLARINI ve ne yapılacağını söyler;
        # VM testinde yalnız "farklı" demesi, eski bulut portuyla kalan kutunun sebebini gizledi.
        $farklar = $null
        try {
            $farklar = Get-JsonFarkliAlanlar -Birinci $yeniAppSettings -Ikinci (Get-Content -LiteralPath $kuruluAyarYolu -Raw -Encoding UTF8)
        } catch {
            Write-KurulumUyari "Kurulu ayar okunamadı, branch-settings.json ile karşılaştırılamadı: $kuruluAyarYolu"
        }
        if ($farklar -and $farklar.Count -gt 0) {
            Write-KurulumUyari "branch-settings.json kurulu ayardan farklı; kurulum KURULU ayarı kullanır ve onu DEĞİŞTİRMEZ."
            Write-KurulumBilgi "Farklı alanlar: $($farklar -join ', ')"
            Write-KurulumBilgi "Kurulu ayarı değiştirmek gerekiyorsa: $kuruluAyarYolu dosyasını düzeltip"
            Write-KurulumBilgi "servisi yeniden başlatın: Restart-Service 'Restaurant BranchBox'"
        }
    }
}

if ($durdurucu -gt 0) {
    Stop-Kurulum -Neden "ön kontrolde $durdurucu sorun var (yukarıda [HATA] satırları)." -SistemDegismedi -Yapilacaklar @(
        "Her [HATA] satırındaki sorunu düzeltip INSTALL.cmd'yi yeniden çalıştırın.")
}

# ---------------------------------------------------------------------------------------------
# [2/6] Kutu ayarı: branch-settings.json'ın Installation dışındaki kısmı + Installation:LanPort'tan Kestrel ucu.
# Geçici dosya kurulumu yapanın TEMP'ine yazılır (parola taşıyabilir) ve sonunda silinir.
# ---------------------------------------------------------------------------------------------
Write-KurulumAdimi -No 2 -Toplam $toplam -Baslik "Kutu ayarı hazırlanıyor"
$geciciAyar = Join-Path $env:TEMP ("branchbox-appsettings-" + [Guid]::NewGuid().ToString("N") + ".json")
[System.IO.File]::WriteAllText($geciciAyar, $yeniAppSettings, (New-Object System.Text.UTF8Encoding($false)))
Write-KurulumTamam "Kutu ayarı üretildi (config\appsettings.json yoksa bu kullanılır)"

$kimlikYolu = Join-Path $kurulumKlasoru "identity\branchbox-identity.json"
$kuruluTokenYolu = Join-Path $kurulumKlasoru "identity\enrollment-token.txt"
$kimlikOnceVar = Test-Path -LiteralPath $kimlikYolu
$kuruluTokenOnceVar = Test-Path -LiteralPath $kuruluTokenYolu
$tokenKopyalanacak = $kurulumTokeni -and -not $kimlikOnceVar -and -not $kuruluTokenOnceVar

# Token motora geçici bir dosyayla verilir; dosya kurulumu yapanın TEMP'indedir ve sonunda silinir.
$geciciToken = $null
if ($tokenKopyalanacak) {
    $geciciToken = Join-Path $env:TEMP ("branchbox-token-" + [Guid]::NewGuid().ToString("N") + ".txt")
    [System.IO.File]::WriteAllText($geciciToken, $kurulumTokeni, (New-Object System.Text.UTF8Encoding($false)))
}

try {
    # -----------------------------------------------------------------------------------------
    # [3/6] Kurulum: VM'de kanıtlanmış motor (install-service.ps1) AYRI bir powershell.exe
    # sürecinde çalışır. Windows PowerShell 5.1'de dış programın (updater) çıktısı transcript'e
    # düşmez; alt sürecin bütün çıktısı burada satır satır hem ekrana hem loga yazılır.
    # -----------------------------------------------------------------------------------------
    Write-KurulumAdimi -No 3 -Toplam $toplam -Baslik "Kurulum (SQL hazırlığı, servisler, güvenlik duvarı, ilk sürüm; ilk kurulum birkaç dakika sürebilir)"
    $motorArgumanlari = @(
        "-DistributionPath", $paketKoku,
        "-InstallRoot", $kurulumKlasoru,
        "-PackagePath", $surumPaketi,
        "-ConfigurationPath", $geciciAyar,
        "-SigningKeyPath", $imzaAnahtari,
        "-HealthUrl", "https://127.0.0.1:$lanPortu/health"
    )
    if ($geciciToken) { $motorArgumanlari += @("-EnrollmentTokenPath", $geciciToken) }

    $motorCikisKodu = Invoke-KurulumAltBetigi -Betik (Join-Path $PSScriptRoot "install-service.ps1") -Argumanlar $motorArgumanlari

    if ($motorCikisKodu -ne 0) {
        Write-KurulumHata "Kurulum adımı başarısız oldu (çıkış kodu $motorCikisKodu). Sebep yukarıdaki son satırlardadır."
        # Motor kuruluma başlamadan servisleri durdurur; düşerse kutu KAPALI kalır (yeniden kurulumda
        # şube satış yapamaz). Kendiliğinden başlatılmaz: düşüş migration sırasındaysa bakım kilidi
        # kararını verir. Durum ve komut açıkça söylenir.
        $duranServisler = @($servisAdi, $agentServisAdi | Where-Object {
                $s = Get-Service -Name $_ -ErrorAction SilentlyContinue
                $s -and $s.Status -ne "Running"
            })
        if ($duranServisler.Count -gt 0) {
            Write-KurulumUyari "Kutu servisleri şu an ÇALIŞMIYOR: $($duranServisler -join ', '). Kutu satış yapamaz."
            Write-KurulumBilgi "Önceki kurulumla devam etmek için: Start-Service '$($duranServisler -join "','")'"
        }
        Stop-Kurulum -Neden "3/6 Kurulum adımı düştü." -Yapilacaklar @(
            "Bakılacak yerler:",
            "  - Güncelleme durumu : $kurulumKlasoru\state\update-state.json (phase, lastError)",
            "  - Olay günlüğü      : Get-WinEvent -LogName Application -MaxEvents 40 | Where-Object ProviderName -in '.NET Runtime','Restaurant BranchBox','Restaurant BranchBox UpdateAgent' | Format-List TimeCreated,LevelDisplayName,Message",
            "DOKUNMAYIN:",
            "  - $kurulumKlasoru\state\update-maintenance.json (silmeyin: eski sürümün yeni şemayla açılmasını önleyen kilittir)",
            "  - $kurulumKlasoru\identity\ (kutunun bulut kimliği)",
            "Sebebi düzelttikten sonra INSTALL.cmd'yi yeniden çalıştırmak güvenlidir: kimlik, ayar ve veriler korunur.")
    }
    Write-KurulumTamam "Kurulum adımı tamamlandı"

    # -----------------------------------------------------------------------------------------
    # [4/6] Token: tek kullanımlık bir sır. Kutuya konduysa kurulum dosyasından silinir; kimlik
    # değerleri yeniden kurulum için dosyada kalır.
    # -----------------------------------------------------------------------------------------
    Write-KurulumAdimi -No 4 -Toplam $toplam -Baslik "Enrollment token'ı"
    if (-not $kurulumTokeni) {
        Write-KurulumBilgi "Kurulum dosyasında token yok."
    } elseif ($tokenKopyalanacak) {
        if ((Test-Path -LiteralPath $kuruluTokenYolu) -or (Test-Path -LiteralPath $kimlikYolu)) {
            Remove-KurulumDosyasiTokeni -Yol $kurulumDosyasiYolu
            Write-KurulumTamam "Token kutuya konuldu; kurulum dosyasındaki kopyası silindi."
        } else {
            Write-KurulumUyari "Token kutuda görünmüyor; kurulum dosyasındaki kopyası silinmedi."
        }
    } elseif ($kimlikOnceVar) {
        Write-KurulumBilgi "Kutunun bulut kimliği zaten var; kurulum dosyasındaki token kullanılmadı."
    } else {
        Write-KurulumUyari "Kutuda daha önce konmuş bir token bekliyor; kurulum dosyasındaki token kullanılmadı."
    }
}
finally {
    if (Test-Path -LiteralPath $geciciAyar) { Remove-Item -LiteralPath $geciciAyar -Force }
    if ($geciciToken -and (Test-Path -LiteralPath $geciciToken)) { Remove-Item -LiteralPath $geciciToken -Force }
}

# ---------------------------------------------------------------------------------------------
# [5/6] Doğrulama: iki servis çalışıyor, sağlık ucu cevap veriyor, güvenlik duvarı kuralı etkin.
# ---------------------------------------------------------------------------------------------
Write-KurulumAdimi -No 5 -Toplam $toplam -Baslik "Doğrulama"
$dogrulamaHatasi = 0
foreach ($ad in @($servisAdi, $agentServisAdi)) {
    $servis = Get-Service -Name $ad -ErrorAction SilentlyContinue
    if ($servis -and $servis.Status -eq "Running") {
        Write-KurulumTamam "Servis çalışıyor: $ad"
    } else {
        Write-KurulumHata "Servis çalışmıyor: $ad ($(if ($servis) { $servis.Status } else { 'kurulu değil' }))"
        $dogrulamaHatasi++
    }
}

# Kutu geçici (kendinden imzalı) sertifikayla açılabilir; sağlık kontrolü yalnız loopback'tedir.
$saglikAdresi = "https://127.0.0.1:$lanPortu/health"
$saglik = $null
$bitis = (Get-Date).AddSeconds(60)
do {
    $saglik = (& curl.exe -k -s --max-time 10 -w " %{http_code}" $saglikAdresi 2>$null) -join ""
    if ($saglik -match '^(Healthy|Degraded) 200$') { break }
    Start-Sleep -Seconds 5
} while ((Get-Date) -lt $bitis)
if ($saglik -match '^(Healthy|Degraded) 200$') {
    Write-KurulumTamam "Sağlık ucu: $($Matches[1]) ($saglikAdresi)"
    if ($Matches[1] -eq "Degraded") {
        # Sebep kutunun kendi denetimlerindedir (bulut bağlantısı, geçici sertifika, saat...); burada tahmin edilmez.
        Write-KurulumBilgi "Degraded: kutu çalışıyor ama bir denetimi tam sağlıklı değil (ilk kurulumda kayıt/aktarım"
        Write-KurulumBilgi "tamamlanana kadar olağandır). Ayrıntı: curl.exe -k https://127.0.0.1:$lanPortu/api/branchbox/status"
    }
} else {
    # curl bağlantı kuramadığında HTTP kodu olarak 000 yazar.
    $saglikMetni = if ($saglik -match '^\s*000$') { "bağlantı kurulamadı (kutu bu portta dinlemiyor)" } else { "'$($saglik.Trim())'" }
    Write-KurulumHata "Sağlık ucu 60 sn içinde sağlıklı cevap vermedi: $saglikMetni ($saglikAdresi)"
    $dogrulamaHatasi++
}

$kural = Get-NetFirewallRule -Name $guvenlikDuvariKurali -ErrorAction SilentlyContinue
if ($kural -and $kural.Enabled -eq "True") {
    Write-KurulumTamam "Güvenlik duvarı kuralı etkin: $guvenlikDuvariKurali (TCP $lanPortu, Özel/Etki alanı)"
} else {
    Write-KurulumHata "Güvenlik duvarı kuralı yok ya da kapalı: $guvenlikDuvariKurali"
    $dogrulamaHatasi++
}

if ($dogrulamaHatasi -gt 0) {
    Stop-Kurulum -Neden "5/6 Doğrulamada $dogrulamaHatasi sorun var." -Yapilacaklar @(
        "Kutunun hataları olay günlüğünde '.NET Runtime' kaynağındadır:",
        "  Get-WinEvent -LogName Application -MaxEvents 40 | Where-Object ProviderName -in '.NET Runtime','Restaurant BranchBox' | Format-List TimeCreated,LevelDisplayName,Message",
        "Servis durumunu görmek için: Get-Service 'Restaurant BranchBox*'",
        "Sebebi düzelttikten sonra INSTALL.cmd'yi yeniden çalıştırmak güvenlidir.")
}

# ---------------------------------------------------------------------------------------------
# [6/6] Sonraki adım: kutunun bulut kimliği durumuna göre.
# ---------------------------------------------------------------------------------------------
Write-KurulumAdimi -No 6 -Toplam $toplam -Baslik "Sonraki adım"
$kayitBekliyor = (Test-Path -LiteralPath $kimlikYolu) -or (Test-Path -LiteralPath $kuruluTokenYolu)
foreach ($satir in (Get-KurulumSonMesaji -KimlikOnceVar $kimlikOnceVar -KayitBekliyor $kayitBekliyor)) {
    Write-KurulumSatiri "  $satir"
}
Write-KurulumSatiri ""
Write-KurulumSatiri "KURULUM TAMAMLANDI." -Renk Green
Write-KurulumSatiri "Log: $script:KurulumLogYolu"
exit 0
