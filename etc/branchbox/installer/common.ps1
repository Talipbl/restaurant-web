# Kurulum paketinin ortak işlevleri. install.ps1, uninstall.ps1, install-service.ps1 ve build-installer.ps1
# bu dosyayı dot-source eder. Windows PowerShell 5.1 ile de çalışır: dosya UTF-8 BOM'lu kalmalıdır
# (BOM'suz dosyayı 5.1 ANSI okur, Türkçe metin bozulur) ve .NET Core'a özgü API kullanılmaz.

$script:KurulumLogYolu = $null

function Set-KurulumLog {
    param([Parameter(Mandatory = $true)][string]$Yol)
    $script:KurulumLogYolu = $Yol
}

# Konsola ve (açıksa) log dosyasına aynı satırı yazar. Çıktı ASCII etiketlerle işaretlenir: Türkçe
# Windows konsolunun varsayılan yazı tiplerinde onay/çarpı işaretleri görünmeyebilir.
function Write-KurulumSatiri {
    param(
        [AllowEmptyString()][string]$Metin = "",
        [ConsoleColor]$Renk
    )

    if ($PSBoundParameters.ContainsKey("Renk")) {
        Write-Host $Metin -ForegroundColor $Renk
    } else {
        Write-Host $Metin
    }

    if ($script:KurulumLogYolu) {
        $zaman = (Get-Date).ToString("HH:mm:ss")
        Add-Content -LiteralPath $script:KurulumLogYolu -Value "$zaman  $Metin" -Encoding UTF8
    }
}

function Write-KurulumAdimi {
    param([int]$No, [int]$Toplam, [string]$Baslik)
    Write-KurulumSatiri ""
    Write-KurulumSatiri "[$No/$Toplam] $Baslik" -Renk Cyan
}

function Write-KurulumTamam { param([string]$Metin) Write-KurulumSatiri "  [TAMAM] $Metin" -Renk Green }
function Write-KurulumUyari { param([string]$Metin) Write-KurulumSatiri "  [UYARI] $Metin" -Renk Yellow }
function Write-KurulumHata { param([string]$Metin) Write-KurulumSatiri "  [HATA]  $Metin" -Renk Red }
function Write-KurulumBilgi { param([string]$Metin) Write-KurulumSatiri "          $Metin" }

function Test-KurulumYonetici {
    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

# Alt betiği AYRI bir powershell.exe sürecinde çalıştırır; stdout+stderr satır satır ekrana ve loga
# gider, çıkış kodu döner. Windows PowerShell 5.1'de: dış programın çıktısı transcript'e düşmez;
# "Stop" altında 2>&1 ilk stderr satırında betiği keser; Türkçe konsol (857) "→" gibi karakterleri
# kaybeder. Bu yüzden çağrı süresince konsol UTF-8'e alınır (alt süreçler aynı konsolu miras alır) ve
# sonra eski hâline döner.
function Invoke-KurulumAltBetigi {
    param(
        [Parameter(Mandatory = $true)][string]$Betik,
        [string[]]$Argumanlar = @()
    )

    $eskiKodlama = $null
    try {
        $eskiKodlama = [Console]::OutputEncoding
        [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
    } catch {
        $eskiKodlama = $null   # Konsol yoksa (ör. çıktı yönlendirilmiş) kodlama değiştirilemez; sorun değil.
    }

    $eskiTercih = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $Betik @Argumanlar 2>&1 |
            ForEach-Object { Write-KurulumSatiri ("    " + $_.ToString()) }
        return $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $eskiTercih
        if ($eskiKodlama) {
            try { [Console]::OutputEncoding = $eskiKodlama } catch { }
        }
    }
}

# Kutu ayarlarının (config/appsettings.json içeriği) kuralları. İlk hatada durmaz; bütün hataları
# döndürür. Hata metinleri ayar DEĞERİ içermez: bağlantı dizesi parola taşıyabilir.
function Get-BranchBoxAyarHatalari {
    param(
        [Parameter(Mandatory = $true)][AllowEmptyString()][string]$Ham,
        [Parameter(Mandatory = $true)]$Ayar
    )

    $hatalar = New-Object System.Collections.Generic.List[string]

    $yerTutucular = @([regex]::Matches($Ham, "<[^>]+>") | ForEach-Object { $_.Value } | Select-Object -Unique)
    foreach ($yerTutucu in $yerTutucular) {
        $hatalar.Add("Doldurulmamış yer tutucu: $yerTutucu")
    }

    # Kimlik sırrı ayar dosyasına YAZILMAZ; tek kaynağı identity/branchbox-identity.json'dır.
    foreach ($eslesme in [regex]::Matches($Ham, '"(Credential|Secret|EnrollmentToken)"\s*:')) {
        $hatalar.Add("Ayar dosyası sır içeremez: $($eslesme.Groups[1].Value)")
    }

    $kutu = $Ayar.BranchBox
    if (-not $kutu) {
        $hatalar.Add("BranchBox bölümü yok.")
    } else {
        foreach ($ad in @("TenantId", "OrganizationUnitId", "BoxId")) {
            $deger = [Guid]::Empty
            if (-not [Guid]::TryParse([string]$kutu.$ad, [ref]$deger) -or $deger -eq [Guid]::Empty) {
                $hatalar.Add("BranchBox:$ad geçerli, boş olmayan bir GUID olmalıdır.")
            }
        }

        if ($kutu.CloudAgent -and $kutu.CloudAgent.Enabled -eq $true) {
            $bulutAdresi = $null
            if (-not [Uri]::TryCreate([string]$kutu.CloudAgent.CloudBaseUrl, [UriKind]::Absolute, [ref]$bulutAdresi) `
                -or $bulutAdresi.Scheme -ne "https") {
                $hatalar.Add("BranchBox:CloudAgent:CloudBaseUrl mutlak bir HTTPS adresi olmalıdır.")
            }
        }
    }

    if (-not $Ayar.ConnectionStrings -or [string]::IsNullOrWhiteSpace([string]$Ayar.ConnectionStrings.Default)) {
        $hatalar.Add("ConnectionStrings:Default zorunludur.")
    }

    return , $hatalar.ToArray()
}

# Şube ayar dosyasının (branch-settings.json) kuralları: Installation bölümü + kutu ayarları.
function Get-SubeAyarHatalari {
    param(
        [Parameter(Mandatory = $true)][AllowEmptyString()][string]$Ham,
        [Parameter(Mandatory = $true)]$Ayar
    )

    $hatalar = New-Object System.Collections.Generic.List[string]
    $kurulum = $Ayar.Installation
    if (-not $kurulum) {
        $hatalar.Add("Installation bölümü yok.")
    } else {
        $klasor = [string]$kurulum.InstallRoot
        # "C:" tek başına sürücüye göreli yoldur, "\\sunucu" ağ yoludur: ikisi de kabul edilmez.
        if ($klasor -notmatch '^[A-Za-z]:\\') {
            $hatalar.Add("Installation:InstallRoot yerel diskte mutlak bir yol olmalıdır (ör. C:\ProgramData\Restaurant\BranchBox).")
        } elseif ($klasor.TrimEnd('\', '/') + "\" -eq [System.IO.Path]::GetPathRoot($klasor)) {
            $hatalar.Add("Installation:InstallRoot sürücü kökü olamaz.")
        }

        $port = 0
        if (-not [int]::TryParse([string]$kurulum.LanPort, [ref]$port) -or $port -lt 1024 -or $port -gt 65535) {
            $hatalar.Add("Installation:LanPort 1024-65535 arasında bir sayı olmalıdır.")
        }
    }

    # Kutunun dinlediği port Installation:LanPort'tan üretilir; ikinci bir kaynak ayrışırdı. Ada bakılır:
    # boş nesne ("Kestrel": {}) koşulda false sayılır.
    if (@($Ayar.PSObject.Properties.Name) -contains "Kestrel") {
        $hatalar.Add("Kestrel bölümü yazılmaz; kutunun portu Installation:LanPort ile verilir.")
    }

    foreach ($hata in (Get-BranchBoxAyarHatalari -Ham $Ham -Ayar $Ayar)) {
        $hatalar.Add($hata)
    }

    return , $hatalar.ToArray()
}

# Şube ayar dosyasından kutunun config/appsettings.json içeriğini üretir: Installation bölümü çıkar,
# Kestrel ucu Installation:LanPort ile eklenir.
function ConvertTo-BranchBoxAppSettingsJson {
    param([Parameter(Mandatory = $true)]$SubeAyari)

    $sonuc = [ordered]@{}
    foreach ($ozellik in $SubeAyari.PSObject.Properties) {
        if ($ozellik.Name -ne "Installation") {
            $sonuc[$ozellik.Name] = $ozellik.Value
        }
    }
    $sonuc["Kestrel"] = [ordered]@{
        Endpoints = [ordered]@{
            Https = [ordered]@{ Url = "https://0.0.0.0:$([int]$SubeAyari.Installation.LanPort)" }
        }
    }

    return ($sonuc | ConvertTo-Json -Depth 20)
}

# Bulut host ekranından indirilen kurulum dosyasının adı. Tarayıcı aynı adı ikinci kez indirince
# "branchbox-install (1).json" yazar; bu yüzden ad önekle aranır.
$script:KurulumDosyasiDeseni = "branchbox-install*.json"

# Kutunun kimlik alanları: ayar yolu -> kurulum dosyasındaki alan adı.
$script:KurulumKimlikAlanlari = [ordered]@{
    "BranchBox:TenantId"                = "tenantId"
    "BranchBox:OrganizationUnitId"      = "organizationUnitId"
    "BranchBox:BoxId"                   = "boxId"
    "BranchBox:CloudAgent:CloudBaseUrl" = "cloudBaseUrl"
}

# Paket klasöründeki kurulum dosyasını bulur. Birden fazla dosya hangi kutunun kurulacağını
# belirsiz bıraktığı için hata olarak döner.
function Find-KurulumDosyasi {
    param([Parameter(Mandatory = $true)][string]$Klasor)

    $dosyalar = @(Get-ChildItem -LiteralPath $Klasor -Filter $script:KurulumDosyasiDeseni -File -ErrorAction SilentlyContinue)
    if ($dosyalar.Count -gt 1) {
        $adlar = ($dosyalar | ForEach-Object { $_.Name }) -join ", "
        return [pscustomobject]@{
            Yol  = $null
            Hata = "Klasörde birden fazla kurulum dosyası var: $adlar. Bu kutunun dosyasını bırakıp diğerlerini silin."
        }
    }

    $yol = if ($dosyalar.Count -eq 1) { $dosyalar[0].FullName } else { $null }
    return [pscustomobject]@{ Yol = $yol; Hata = $null }
}

# Kurulum dosyasını okur. Hata metni dosyanın içeriğini taşımaz: 5.1 JSON hatasında metnin tamamını
# (token dahil) istisna mesajına koyar.
function Read-KurulumDosyasi {
    param([Parameter(Mandatory = $true)][string]$Yol)

    $hatalar = New-Object System.Collections.Generic.List[string]
    $dosya = $null
    try {
        $dosya = Get-Content -LiteralPath $Yol -Raw -Encoding UTF8 | ConvertFrom-Json
    } catch {
        $dosya = $null
        $hatalar.Add("Kurulum dosyası geçerli JSON değil. Bulut host ekranından yeniden indirin.")
    }

    if ($dosya -and [string]$dosya.formatVersion -ne "1") {
        $hatalar.Add("Kurulum dosyasının biçimi bu kurulum paketiyle uyumsuz. Paketin ve bulutun sürümünü kontrol edin.")
    }

    return [pscustomobject]@{ Dosya = $dosya; Hatalar = $hatalar.ToArray() }
}

# Ayar nesnesinde iki nokta üst üste ile ayrılmış yolun değeri; yol yoksa $null.
function Get-AyarDegeri {
    param($Ayar, [Parameter(Mandatory = $true)][string]$Yol)

    $deger = $Ayar
    foreach ($parca in $Yol.Split(':')) {
        if ($null -eq $deger) { return $null }
        $deger = $deger.$parca
    }
    return $deger
}

# Kutunun kimlik değerlerini çözer. Kurulum dosyası varsa değerler ondan gelir; şube ayar dosyası
# aynı alanı FARKLI bir değerle taşıyorsa hangi kutunun kurulacağı belirsizdir ve kurulum durur.
# Hata metinlerinde değer yoktur, yalnız alan adı vardır.
function Resolve-KurulumKimligi {
    param($KurulumDosyasi, $SubeAyari)

    $hatalar = New-Object System.Collections.Generic.List[string]
    $kimlik = [ordered]@{}
    $eksik = $false

    foreach ($yol in $script:KurulumKimlikAlanlari.Keys) {
        $subeDegeri = [string](Get-AyarDegeri -Ayar $SubeAyari -Yol $yol)
        $subeDolu = -not [string]::IsNullOrWhiteSpace($subeDegeri) -and $subeDegeri -notmatch '^<.*>$'

        if ($KurulumDosyasi) {
            $dosyaDegeri = [string]$KurulumDosyasi.($script:KurulumKimlikAlanlari[$yol])
            $kimlik[$yol] = $dosyaDegeri
            if ($subeDolu -and $subeDegeri.TrimEnd('/') -ne $dosyaDegeri.TrimEnd('/')) {
                $hatalar.Add("branch-settings.json'daki $yol kurulum dosyasındakinden farklı. Alanı branch-settings.json'dan silin ya da bu kutunun kurulum dosyasını koyun.")
            }
        } else {
            $kimlik[$yol] = $subeDegeri
            if (-not $subeDolu) { $eksik = $true }
        }
    }

    if ($eksik) {
        $hatalar.Add("Kurulum dosyası yok. Bulut host ekranında Şube kutuları > bu kutu > 'Kurulum Paketini İndir' ile kutuya özel zip'i indirin; ya da 'Kurulum dosyasını indir' ile yalnız dosyayı alıp INSTALL.cmd'nin yanına koyun.")
    }

    return [pscustomobject]@{ Kimlik = $kimlik; Hatalar = $hatalar.ToArray() }
}

# Şube ayar dosyası yokken kullanılan değerler; branch-settings.template.json ile aynıdır.
function Get-SubeAyarVarsayilanlari {
    $varsayilan = [ordered]@{
        Installation      = [ordered]@{ InstallRoot = "C:\ProgramData\Restaurant\BranchBox"; LanPort = 8443 }
        ConnectionStrings = [ordered]@{ Default = "Server=.\SQLEXPRESS;Database=RestaurantBranchBox;Trusted_Connection=True;TrustServerCertificate=true" }
    }
    return ($varsayilan | ConvertTo-Json -Depth 5 | ConvertFrom-Json)
}

# Çözülen kimliği şube ayarına yazar; eksik bölümler oluşturulur ve bulut ajanı açık gelir.
function Set-SubeAyariKimligi {
    param([Parameter(Mandatory = $true)]$SubeAyari, [Parameter(Mandatory = $true)]$Kimlik)

    if (-not $SubeAyari.BranchBox) {
        $SubeAyari | Add-Member -NotePropertyName BranchBox -NotePropertyValue ([pscustomobject]@{}) -Force
    }
    if (-not $SubeAyari.BranchBox.CloudAgent) {
        $SubeAyari.BranchBox | Add-Member -NotePropertyName CloudAgent -NotePropertyValue ([pscustomobject]@{ Enabled = $true }) -Force
    }

    $SubeAyari.BranchBox | Add-Member -NotePropertyName TenantId -NotePropertyValue $Kimlik["BranchBox:TenantId"] -Force
    $SubeAyari.BranchBox | Add-Member -NotePropertyName OrganizationUnitId -NotePropertyValue $Kimlik["BranchBox:OrganizationUnitId"] -Force
    $SubeAyari.BranchBox | Add-Member -NotePropertyName BoxId -NotePropertyValue $Kimlik["BranchBox:BoxId"] -Force
    $SubeAyari.BranchBox.CloudAgent | Add-Member -NotePropertyName CloudBaseUrl -NotePropertyValue $Kimlik["BranchBox:CloudAgent:CloudBaseUrl"] -Force
}

# Kurulum dosyasının ekrana ve loga yazılan özeti. Token değeri yazılmaz; yalnız var olup olmadığı.
function Write-KurulumDosyasiOzeti {
    param([Parameter(Mandatory = $true)]$Dosya)

    Write-KurulumTamam ("Kurulum dosyası: kutu '{0}' ({1})" -f $Dosya.boxName, $Dosya.boxId)
    if ([string]::IsNullOrWhiteSpace([string]$Dosya.enrollmentToken)) {
        Write-KurulumBilgi "Dosyada token yok; kutu kayıtlıysa mevcut kimliğiyle kurulur."
    } else {
        Write-KurulumBilgi "Dosyada enrollment token'ı var (son kullanma: $($Dosya.enrollmentTokenExpiresAt))."
    }
}

# Kutuya konan token'ı kurulum dosyasından siler; kimlik değerleri yeniden kurulum için kalır.
function Remove-KurulumDosyasiTokeni {
    param([Parameter(Mandatory = $true)][string]$Yol)

    $dosya = Get-Content -LiteralPath $Yol -Raw -Encoding UTF8 | ConvertFrom-Json
    $dosya.PSObject.Properties.Remove("enrollmentToken")
    $dosya.PSObject.Properties.Remove("enrollmentTokenExpiresAt")
    [System.IO.File]::WriteAllText($Yol, ($dosya | ConvertTo-Json -Depth 5), (New-Object System.Text.UTF8Encoding($false)))
}

# Kurulumun son adımında söylenecekler, kutunun bulut kimliği durumuna göre.
function Get-KurulumSonMesaji {
    param([bool]$KimlikOnceVar, [bool]$KayitBekliyor)

    $satirlar = New-Object System.Collections.Generic.List[string]
    if ($KimlikOnceVar) {
        $satirlar.Add("Kutu buluta zaten kayıtlı. Bulut host ekranında (Şube kutuları) durumunu kontrol edin.")
    } elseif ($KayitBekliyor) {
        $satirlar.Add("Kutu birkaç dakika içinde buluta kaydolur: bulut host ekranında (Şube kutuları) bu kutu")
        $satirlar.Add("'Enrolled' görünmeli. Token kullanılınca kutudaki kopyası da silinir.")
    } else {
        $satirlar.Add("Kutunun bulut kimliği yok; buluta kaydolması için:")
        $satirlar.Add("1. Bulut host ekranında Şube kutuları > bu kutu > 'Kurulum dosyasını indir'.")
        $satirlar.Add("2. Dosyayı INSTALL.cmd'nin yanına koyun.")
        $satirlar.Add("3. INSTALL.cmd'yi yeniden çalıştırın (kurulum ve veriler korunur).")
    }
    $satirlar.Add("")
    $satirlar.Add("Terminal adresi ve QR kodu bulut kutu ekranındadır (Şube kutuları > bu kutu); kutu buluta")
    $satirlar.Add("bağlandıktan sonra görünür. Gerçek LAN sertifikası gelene kadar tarayıcılar uyarı gösterir.")
    return , $satirlar.ToArray()
}

# İki JSON metnini özellik sırasından bağımsız karşılaştırır.
function ConvertTo-KanonikJson {
    # Mandatory DEĞİL: zorunlu parametre $null'u reddeder; eksik alan ve JSON null'u burada ele alınır.
    param($Deger)

    if ($null -eq $Deger) { return "null" }
    if ($Deger -is [System.Management.Automation.PSCustomObject]) {
        $parcalar = foreach ($ozellik in ($Deger.PSObject.Properties | Sort-Object Name)) {
            (ConvertTo-Json -InputObject $ozellik.Name -Compress) + ":" + (ConvertTo-KanonikJson -Deger $ozellik.Value)
        }
        return "{" + ($parcalar -join ",") + "}"
    }
    if ($Deger -is [System.Array]) {
        $parcalar = foreach ($oge in $Deger) { ConvertTo-KanonikJson -Deger $oge }
        return "[" + ($parcalar -join ",") + "]"
    }
    return (ConvertTo-Json -InputObject $Deger -Compress)
}

# İki JSON arasında farklı olan alanların YOLLARINI döndürür (ör. BranchBox:CloudAgent:CloudBaseUrl).
# Değer döndürmez: bağlantı dizesi parola taşıyabilir, uyarı metnine yalnız alan adı girer.
function Get-JsonFarkliAlanlar {
    param([string]$Birinci, [string]$Ikinci)

    $farklar = New-Object System.Collections.Generic.List[string]
    $karsilastir = {
        param($A, $B, [string]$Yol)
        $nesneA = $A -is [System.Management.Automation.PSCustomObject]
        $nesneB = $B -is [System.Management.Automation.PSCustomObject]
        if ($nesneA -and $nesneB) {
            $adlar = @(@($A.PSObject.Properties.Name) + @($B.PSObject.Properties.Name) | Sort-Object -Unique)
            foreach ($ad in $adlar) {
                $altYol = if ($Yol) { "${Yol}:$ad" } else { $ad }
                & $karsilastir $A.$ad $B.$ad $altYol
            }
        } elseif ((ConvertTo-KanonikJson -Deger $A) -cne (ConvertTo-KanonikJson -Deger $B)) {
            $farklar.Add($Yol)
        }
    }
    & $karsilastir ($Birinci | ConvertFrom-Json) ($Ikinci | ConvertFrom-Json) ""
    return , $farklar.ToArray()
}

function Test-JsonEsit {
    param([string]$Birinci, [string]$Ikinci)
    $a = ConvertTo-KanonikJson -Deger ($Birinci | ConvertFrom-Json)
    $b = ConvertTo-KanonikJson -Deger ($Ikinci | ConvertFrom-Json)
    return $a -ceq $b
}

# Bağlantı dizesinin gösterilebilir özeti. Dizenin kendisi hiçbir çıktıya yazılmaz: SQL kimlik
# doğrulamasında parola taşır.
function Get-BaglantiOzeti {
    param([Parameter(Mandatory = $true)][string]$BaglantiDizesi)
    try {
        # Builder bir sözlüktür; değerler indeksleyiciyle okunur (bkz. install.ps1 SQL denetimi).
        $builder = New-Object System.Data.SqlClient.SqlConnectionStringBuilder($BaglantiDizesi)
        $kimlik = if ([bool]$builder["Integrated Security"]) { "Windows kimliği" } else { "SQL kimliği" }
        return "Sunucu: $($builder["Data Source"]), Veritabanı: $($builder["Initial Catalog"]), $kimlik"
    } catch {
        return "(bağlantı dizesi çözümlenemedi)"
    }
}

# Özel anahtar olabilecek dosyaları döndürür (paket hazırlamada; özel anahtar pakete asla girmez).
# Ada yalnız anahtar uzantılarında bakılır: self-contained .NET'in kendi System.Private.*.dll
# dosyaları "private" geçen her adı yakalardı. PEM başlığı yalnız metin dosyalarında aranır; ikili
# dosyada aramak yanlış alarm üretir. Klasördeki zip'lerin (imzalı sürüm paketi) girdilerine de bakılır.
function Get-OzelAnahtarSizintisi {
    param([Parameter(Mandatory = $true)][string]$Kok)

    $anahtarUzantilari = @(".pem", ".key")
    $sertifikaKaplari = @(".pfx", ".p12")
    $metinUzantilari = @(".pem", ".key", ".txt", ".json", ".ps1", ".cmd", ".config", ".xml", ".cer", ".crt", "")
    $pemBasligi = "PRIVATE" + " KEY"   # Bu dosya pakete girer; başlık düz metin olarak geçmesin.

    $supheli = { param([string]$Ad, [string]$Uzanti, [scriptblock]$Icerik)
        $uzanti = $Uzanti.ToLowerInvariant()
        if ($sertifikaKaplari -contains $uzanti) { return $true }
        if ($anahtarUzantilari -contains $uzanti -and $Ad -like "*private*") { return $true }
        if ($metinUzantilari -contains $uzanti) { return ((& $Icerik) -match $pemBasligi) }
        return $false
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $kokTam = (Resolve-Path -LiteralPath $Kok).ProviderPath.TrimEnd('\') + "\"
    foreach ($dosya in (Get-ChildItem -LiteralPath $Kok -Recurse -File)) {
        $goreli = $dosya.FullName.Substring($kokTam.Length)
        $yol = $dosya.FullName
        if (& $supheli $dosya.Name $dosya.Extension { Get-Content -LiteralPath $yol -Raw -ErrorAction SilentlyContinue }) {
            $goreli
        }

        if ($dosya.Extension -eq ".zip") {
            $zip = [System.IO.Compression.ZipFile]::OpenRead($dosya.FullName)
            try {
                foreach ($girdi in $zip.Entries) {
                    if ($girdi.Name -eq "") { continue }
                    $oku = {
                        $akis = $girdi.Open()
                        try { (New-Object System.IO.StreamReader($akis)).ReadToEnd() } finally { $akis.Dispose() }
                    }.GetNewClosure()
                    if (& $supheli $girdi.Name ([System.IO.Path]::GetExtension($girdi.Name)) $oku) {
                        "$goreli!$($girdi.FullName)"
                    }
                }
            } finally {
                $zip.Dispose()
            }
        }
    }
}

# Kurulumu yapan hesabın SQL Server'a bağlanıp bağlanamadığı ve sysadmin olup olmadığı. Veritabanı
# ilk kurulumda henüz yoktur; bağlantı master'a sınanır. Builder bir sözlüktür: PowerShell
# "$builder.InitialCatalog = ..." atamasını özelliğe değil "InitialCatalog" adlı ANAHTARA yazar ve
# "anahtar sözcük desteklenmiyor" ile düşer (VM'de yaşandı). Yalnız indeksleyici kullanılır.
function Get-SqlOnKontrolSonucu {
    param([Parameter(Mandatory = $true)][string]$BaglantiDizesi)

    $sonuc = [pscustomobject]@{ WindowsKimligi = $false; Sysadmin = $false; Hata = $null }
    try {
        $builder = New-Object System.Data.SqlClient.SqlConnectionStringBuilder($BaglantiDizesi)
        $builder["Initial Catalog"] = "master"
        $builder["Connect Timeout"] = 10
        $sonuc.WindowsKimligi = [bool]$builder["Integrated Security"]
        $baglanti = New-Object System.Data.SqlClient.SqlConnection($builder.ToString())
        try {
            $baglanti.Open()
            $komut = $baglanti.CreateCommand()
            $komut.CommandText = "SELECT IS_SRVROLEMEMBER('sysadmin')"
            $sonuc.Sysadmin = ([int]$komut.ExecuteScalar()) -eq 1
        } finally {
            $baglanti.Dispose()
        }
    } catch {
        $sonuc.Hata = Get-BaglantiHataMesaji -Hata $_.Exception -BaglantiDizesi $BaglantiDizesi
    }
    return $sonuc
}

# Bağlantı denemesinden gelen istisnanın gösterilebilir mesajı. PowerShell, .NET metodundan (Open())
# fırlayan istisnayı MethodInvocationException içine sarar; zincir açılıp SqlException aranır, yoksa
# en içteki istisna kullanılır. Bağlantı dizesinin parolası mesajda geçerse maskelenir.
function Get-BaglantiHataMesaji {
    param(
        [Parameter(Mandatory = $true)][System.Exception]$Hata,
        [string]$BaglantiDizesi
    )

    $zincir = @()
    for ($e = $Hata; $e; $e = $e.InnerException) { $zincir += $e }
    $sql = $zincir | Where-Object { $_ -is [System.Data.SqlClient.SqlException] } | Select-Object -First 1
    $mesaj = if ($sql) { $sql.Message } else {
        $ic = $zincir[-1]
        "$($ic.GetType().Name): $($ic.Message)"
    }

    if ($BaglantiDizesi) {
        try {
            $parola = [string](New-Object System.Data.SqlClient.SqlConnectionStringBuilder($BaglantiDizesi))["Password"]
            if ($parola) { $mesaj = $mesaj.Replace($parola, "***") }
        } catch { }
    }
    return $mesaj
}

# Paket içi özet listesi: her satır "<sha256>  <göreli yol>" (sha256sum biçimi, '/' ayraçlı).
function Get-PaketIcerigiSatirlari {
    param(
        [Parameter(Mandatory = $true)][string]$Kok,
        [string[]]$Haric = @()
    )

    $kokTam = (Resolve-Path -LiteralPath $Kok).ProviderPath.TrimEnd('\') + "\"
    Get-ChildItem -LiteralPath $Kok -Recurse -File |
        ForEach-Object {
            $goreli = $_.FullName.Substring($kokTam.Length).Replace('\', '/')
            if ($Haric -notcontains $goreli) {
                $ozet = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
                "$ozet  $goreli"
            }
        } |
        Sort-Object { $_.Substring(66) }
}

function Get-PaketButunlukHatalari {
    param(
        [Parameter(Mandatory = $true)][string]$Kok,
        [Parameter(Mandatory = $true)][string]$ListeYolu
    )

    $hatalar = New-Object System.Collections.Generic.List[string]
    if (-not (Test-Path -LiteralPath $ListeYolu -PathType Leaf)) {
        $hatalar.Add("Paket içerik listesi yok: $([System.IO.Path]::GetFileName($ListeYolu))")
        return , $hatalar.ToArray()
    }

    foreach ($satir in (Get-Content -LiteralPath $ListeYolu -Encoding UTF8)) {
        if ([string]::IsNullOrWhiteSpace($satir)) { continue }
        if ($satir -notmatch '^([0-9a-f]{64})  (.+)$') {
            $hatalar.Add("Paket içerik listesinde bozuk satır.")
            continue
        }

        $beklenen = $Matches[1]
        $goreli = $Matches[2]
        $yol = Join-Path $Kok ($goreli.Replace('/', '\'))
        if (-not (Test-Path -LiteralPath $yol -PathType Leaf)) {
            $hatalar.Add("Eksik dosya: $goreli")
        } elseif ((Get-FileHash -LiteralPath $yol -Algorithm SHA256).Hash.ToLowerInvariant() -ne $beklenen) {
            $hatalar.Add("Değişmiş dosya: $goreli")
        }
    }

    return , $hatalar.ToArray()
}
