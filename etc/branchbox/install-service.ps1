#Requires -RunAsAdministrator
# Windows PowerShell 5.1 ile de çalışır: temiz bir kutuda PowerShell 7 kurulu olmayabilir.
param(
    [Parameter(Mandatory = $true)][string]$DistributionPath,
    [Parameter(Mandatory = $true)][string]$InstallRoot,
    [Parameter(Mandatory = $true)][string]$PackagePath,
    [Parameter(Mandatory = $true)][string]$ConfigurationPath,
    # Dosya adı manifestteki signingKeyId olmalıdır (ör. release-2026.pem -> "release-2026").
    [Parameter(Mandatory = $true)][string]$SigningKeyPath,
    # İsteğe bağlı: kutu kimliğini almışsa (yeniden kurulum) ya da token sonradan verilecekse boş
    # bırakılır. Token yalnız ne kimlik ne de kurulu bir token varken kopyalanır.
    [string]$EnrollmentTokenPath,
    [Uri]$HealthUrl = "https://127.0.0.1:8443/health",
    [string]$ServiceName = "Restaurant BranchBox"
)

$ErrorActionPreference = "Stop"
# Göreli yollar PowerShell konumuna ($PWD) göre çözülür. [IO.Path]::GetFullPath sürecin .NET
# dizinine bakar; `cd` onu değiştirmez ve yönetici PowerShell'de o dizin System32'dir.
$DistributionPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($DistributionPath)
$InstallRoot = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($InstallRoot)
$PackagePath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PackagePath)
$ConfigurationPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ConfigurationPath)
$SigningKeyPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($SigningKeyPath)
if ($EnrollmentTokenPath) {
    $EnrollmentTokenPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($EnrollmentTokenPath)
}

foreach ($required in @($DistributionPath, $PackagePath, $ConfigurationPath, $SigningKeyPath)) {
    if (-not (Test-Path -LiteralPath $required)) { throw "Gerekli yol bulunamadı: $required" }
}
if ($EnrollmentTokenPath -and -not (Test-Path -LiteralPath $EnrollmentTokenPath)) {
    throw "Enrollment token dosyası bulunamadı: $EnrollmentTokenPath"
}
if (-not $HealthUrl.IsAbsoluteUri -or $HealthUrl.Scheme -notin @("http", "https")) {
    throw "HealthUrl mutlak bir HTTP/HTTPS adresi olmalıdır: $HealthUrl"
}
if (-not [Environment]::Is64BitOperatingSystem) {
    throw "BranchBox paketi win-x64 içindir; bu işletim sistemi 64 bit değil."
}

# Hesaplar SID ile verilir: yerelleştirilmiş Windows'ta "NT AUTHORITY\LOCAL SERVICE" adı çözülmeyebilir.
$localServiceSid = New-Object System.Security.Principal.SecurityIdentifier("S-1-5-19")
$localSystemSid = New-Object System.Security.Principal.SecurityIdentifier("S-1-5-18")
$administratorsSid = New-Object System.Security.Principal.SecurityIdentifier("S-1-5-32-544")

# Kutu yanlış kiracı/şube kimliğiyle ya da boş BoxId ile açılırsa hata servis başladıktan sonra, olay
# günlüğünde görünür ve updater kurulumu "sağlıksız" diye geri alır. Şablondaki yer tutucular burada
# yakalanır. Doğrulanan, kurulumda ETKİN olacak dosyadır: var olan config/appsettings.json korunur.
function Assert-BranchBoxConfiguration {
    param([Parameter(Mandatory = $true)][string]$Path)

    $raw = Get-Content -LiteralPath $Path -Raw -Encoding UTF8
    if ($raw -match "<[^>]+>") {
        throw "Yapılandırmada doldurulmamış yer tutucu var ($($Matches[0])): $Path"
    }

    $configuration = $raw | ConvertFrom-Json
    $box = $configuration.BranchBox
    if (-not $box) { throw "BranchBox bölümü yok: $Path" }

    foreach ($name in @("TenantId", "OrganizationUnitId", "BoxId")) {
        $parsed = [Guid]::Empty
        if (-not [Guid]::TryParse([string]$box.$name, [ref]$parsed) -or $parsed -eq [Guid]::Empty) {
            throw "BranchBox:$name geçerli, boş olmayan bir GUID olmalıdır: $Path"
        }
    }

    if ($box.CloudAgent -and $box.CloudAgent.Enabled -eq $true) {
        $cloudUri = $null
        if (-not [Uri]::TryCreate([string]$box.CloudAgent.CloudBaseUrl, [UriKind]::Absolute, [ref]$cloudUri) `
            -or $cloudUri.Scheme -ne "https") {
            throw "BranchBox:CloudAgent:CloudBaseUrl mutlak bir HTTPS adresi olmalıdır: $Path"
        }
    }

    if (-not $configuration.ConnectionStrings -or [string]::IsNullOrWhiteSpace([string]$configuration.ConnectionStrings.Default)) {
        throw "ConnectionStrings:Default zorunludur: $Path"
    }

    # Kimlik sırrı ayar dosyasına YAZILMAZ; tek kaynağı identity/branchbox-identity.json'dır.
    if ($raw -match '"(Credential|Secret|EnrollmentToken)"\s*:') {
        throw "Yapılandırma dosyası sır içeremez ($($Matches[1])): $Path"
    }
}

# Servis yolu, başlangıç türü ve hesabı sc.exe ile DEĞİL, Win32_Service.Change ile yazılır. Windows
# PowerShell 5.1 dış programa boş argümanı hiç geçirmez (sc.exe `password= ""` değersiz kalır ve düşer)
# ve iç tırnak içeren argümanı kaçışlamadan tırnağa sarar (binPath bozulur). CIM çağrısında değerler
# komut satırından geçmez; iki PowerShell sürümünde de aynı davranır.
function Set-BranchBoxServiceConfiguration {
    param(
        [Parameter(Mandatory = $true)][string]$Name,
        [Parameter(Mandatory = $true)][string]$BinaryPath,
        [Parameter(Mandatory = $true)][string]$Account
    )

    $serviceObject = Get-CimInstance -ClassName Win32_Service -Filter ("Name = '{0}'" -f $Name)
    if (-not $serviceObject) { throw "Servis bulunamadı: $Name" }

    $result = Invoke-CimMethod -InputObject $serviceObject -MethodName Change -Arguments @{
        PathName      = $BinaryPath
        StartMode     = "Automatic"
        StartName     = $Account
        StartPassword = ""
    }
    if ($result.ReturnValue -ne 0) {
        throw "Servis yapılandırılamadı: $Name ($Account). Win32_Service.Change dönüş kodu: $($result.ReturnValue)"
    }
}

$toolsPath = Join-Path $InstallRoot "tools"
$configPath = Join-Path $InstallRoot "config"
$bootstrapperToolsPath = Join-Path $toolsPath "bootstrapper"
$updaterToolsPath = Join-Path $toolsPath "updater"
# bkz. REST-331 Faz 3 - yetkili güncelleme servisi (LocalSystem, ağa açılmaz).
$updateAgentToolsPath = Join-Path $toolsPath "update-agent"
$updateAgentServiceName = "Restaurant BranchBox UpdateAgent"
$writableServicePaths = @((Join-Path $InstallRoot "data"), (Join-Path $InstallRoot "identity"), (Join-Path $InstallRoot "logs"))
$signingKeysPath = Join-Path $configPath "update-keys"
$installedConfiguration = Join-Path $configPath "appsettings.json"
if (Test-Path -LiteralPath $installedConfiguration) {
    Write-Host "Mevcut yapılandırma korunuyor: $installedConfiguration"
    Assert-BranchBoxConfiguration -Path $installedConfiguration
} else {
    Assert-BranchBoxConfiguration -Path $ConfigurationPath
}

foreach ($directory in @($InstallRoot, $toolsPath, $bootstrapperToolsPath, $updaterToolsPath, $updateAgentToolsPath, $configPath, $signingKeysPath, (Join-Path $InstallRoot "state"), (Join-Path $InstallRoot "backups"), (Join-Path $InstallRoot "releases")) + $writableServicePaths) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
}

$service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($service -and $service.Status -ne "Stopped") {
    Stop-Service -Name $ServiceName
}

# Agent durdurulmadan araçlar kopyalanmaz: çalışan agent updater'ı tam bu sırada başlatabilirdi.
$updateAgentService = Get-Service -Name $updateAgentServiceName -ErrorAction SilentlyContinue
if ($updateAgentService -and $updateAgentService.Status -ne "Stopped") {
    Stop-Service -Name $updateAgentServiceName
}

Copy-Item (Join-Path $DistributionPath "tools/bootstrapper/*") $bootstrapperToolsPath -Recurse -Force
Copy-Item (Join-Path $DistributionPath "tools/updater/*") $updaterToolsPath -Recurse -Force
Copy-Item (Join-Path $DistributionPath "tools/update-agent/*") $updateAgentToolsPath -Recurse -Force
if (-not (Test-Path -LiteralPath $installedConfiguration)) {
    Copy-Item -LiteralPath $ConfigurationPath $installedConfiguration
}

# Anahtar keyId adıyla eklenir; var olan anahtarlar KORUNUR. Rotasyon böyle yürür: yeni anahtar
# yanına konur, iki anahtar bir süre birlikte kabul edilir, eski anahtar sonra elle silinir.
$installedSigningKey = Join-Path $signingKeysPath ([System.IO.Path]::GetFileName($SigningKeyPath))
if (-not (Test-Path -LiteralPath $installedSigningKey)) {
    Copy-Item -LiteralPath $SigningKeyPath $installedSigningKey
}

$identityPath = Join-Path $InstallRoot "identity"
$installedIdentity = Join-Path $identityPath "branchbox-identity.json"
$installedEnrollmentToken = Join-Path $identityPath "enrollment-token.txt"
if ($EnrollmentTokenPath `
    -and -not (Test-Path -LiteralPath $installedIdentity) `
    -and -not (Test-Path -LiteralPath $installedEnrollmentToken)) {
    Copy-Item -LiteralPath $EnrollmentTokenPath $installedEnrollmentToken
}
if (-not (Test-Path -LiteralPath $installedIdentity) -and -not (Test-Path -LiteralPath $installedEnrollmentToken)) {
    Write-Warning ("Kutunun ne kimliği ne de enrollment token'ı var; kurulum tamamlanır ama kutu buluta " +
        "kaydolamaz. Token'ı bulutta üretip betiği -EnrollmentTokenPath ile yeniden çalıştırın.")
}

# New-EventLog PowerShell 7'de yok; .NET çağrısı iki sürümde de çalışır.
if (-not [System.Diagnostics.EventLog]::SourceExists("Restaurant BranchBox")) {
    [System.Diagnostics.EventLog]::CreateEventSource("Restaurant BranchBox", "Application")
}

$bootstrapper = Join-Path $toolsPath "bootstrapper/Restaurant.BranchBox.Bootstrapper.exe"
$binaryPath = '"' + $bootstrapper + '" --root "' + $InstallRoot + '"'
if (-not $service) {
    New-Service -Name $ServiceName -BinaryPathName $binaryPath -StartupType Automatic -DisplayName "Restaurant BranchBox" | Out-Null
}
Set-BranchBoxServiceConfiguration -Name $ServiceName -BinaryPath $binaryPath -Account "NT AUTHORITY\LocalService"
sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/15000/restart/60000 | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Servis recovery seçenekleri ayarlanamadı." }

$readAcl = Get-Acl $InstallRoot
$readRule = New-Object System.Security.AccessControl.FileSystemAccessRule(
    $localServiceSid,
    "ReadAndExecute",
    "ContainerInherit,ObjectInherit",
    "None",
    "Allow")
$readAcl.SetAccessRule($readRule)
Set-Acl -LiteralPath $InstallRoot -AclObject $readAcl

foreach ($writablePath in $writableServicePaths) {
    if ($writablePath -eq $identityPath) { continue }
    $acl = Get-Acl $writablePath
    $modifyRule = New-Object System.Security.AccessControl.FileSystemAccessRule(
        $localServiceSid,
        "Modify",
        "ContainerInherit,ObjectInherit",
        "None",
        "Allow")
    $acl.SetAccessRule($modifyRule)
    Set-Acl -LiteralPath $writablePath -AclObject $acl
}

# Kimlik dizini sır materyali taşır; miras alınan kullanıcı izinleri kaldırılır. Servis,
# SYSTEM ve yöneticiler dışında erişim verilmez.
$identityAcl = Get-Acl $identityPath
$identityAcl.SetAccessRuleProtection($true, $false)
$identityPermissions = @(
    @{ Principal = $localServiceSid; Rights = "Modify" },
    @{ Principal = $localSystemSid; Rights = "FullControl" },
    @{ Principal = $administratorsSid; Rights = "FullControl" }
)
foreach ($permission in $identityPermissions) {
    $identityRule = New-Object System.Security.AccessControl.FileSystemAccessRule(
        $permission.Principal,
        $permission.Rights,
        "ContainerInherit,ObjectInherit",
        "None",
        "Allow")
    $identityAcl.AddAccessRule($identityRule) | Out-Null
}
Set-Acl -LiteralPath $identityPath -AclObject $identityAcl

$updater = Join-Path $toolsPath "updater/Restaurant.BranchBox.Updater.exe"

# SQL hazırlığı apply'dan ÖNCE: apply servisi başlatıp health bekler; kutu hesabının (LocalService)
# login'i yoksa servis veritabanına bağlanamaz ve ilk kurulum geri alınır. Aynı adım agent'a
# (LocalSystem) yedek/geri yükleme yetkisini ve SQL Server hesabına backups/ yazma iznini verir.
& $updater provision-database --root $InstallRoot
if ($LASTEXITCODE -ne 0) { throw "SQL Server hazırlığı başarısız oldu (yönetici hesabının SQL Server'da sysadmin olması gerekir)." }

# Terminaller kutuya LAN'dan bağlanır. Kural porta bağlıdır, programa değil: çalışan exe her sürümde
# releases/<sürüm>/ altında başka bir yoldadır. Genel (Public) ağ profiline açılmaz.
$firewallRuleName = "RestaurantBranchBox-Https"
$lanPort = $HealthUrl.Port
Get-NetFirewallRule -Name $firewallRuleName -ErrorAction SilentlyContinue | Remove-NetFirewallRule
New-NetFirewallRule -Name $firewallRuleName -DisplayName "Restaurant BranchBox (HTTPS $lanPort)" `
    -Direction Inbound -Protocol TCP -LocalPort $lanPort -Profile Domain, Private -Action Allow | Out-Null
$publicProfiles = @(Get-NetConnectionProfile -ErrorAction SilentlyContinue | Where-Object { $_.NetworkCategory -eq "Public" })
if ($publicProfiles.Count -gt 0) {
    $publicAliases = ($publicProfiles | ForEach-Object { $_.InterfaceAlias }) -join ", "
    Write-Warning ("Ağ profili 'Genel' olan bağlantı var: $publicAliases. Güvenlik duvarı kuralı Genel profile " +
        "açılmadı; terminaller bağlanamaz. Şube ağını Özel yapın: " +
        "Set-NetConnectionProfile -InterfaceAlias <ad> -NetworkCategory Private")
}

& $updater apply --package $PackagePath --root $InstallRoot --service-name $ServiceName --health-url $HealthUrl.AbsoluteUri
if ($LASTEXITCODE -ne 0) { throw "İlk BranchBox kurulumu başarısız oldu." }

# Yeniden kurulumda (ör. token vermek için) aynı paketin journal'ı zaten Healthy'dir ve updater hiçbir
# şey yapmadan döner; servisi yukarıda durdurduğumuz için kutu KAPALI kalırdı. İlk kurulumda apply
# servisi zaten başlatmıştır, bu adım o durumda etkisizdir.
if ((Get-Service -Name $ServiceName).Status -ne "Running") {
    Start-Service -Name $ServiceName
}

# bkz. REST-331 Faz 3 - yetkili güncelleme servisi. LocalSystem çalışır çünkü updater servisi
# durdurur, release/pointer yazar ve veritabanını geri yükler; kutu servisi (LocalService) bunları
# yapamaz. Ağa açılmaz, bulutla konuşmaz: yalnız data/rollout altındaki isteği okur, paketi kendi
# dizinine (state/update-agent) kopyalayıp imzasını config/update-keys ile yeniden doğrular.
if (-not [System.Diagnostics.EventLog]::SourceExists($updateAgentServiceName)) {
    [System.Diagnostics.EventLog]::CreateEventSource($updateAgentServiceName, "Application")
}

$updateAgent = Join-Path $updateAgentToolsPath "Restaurant.BranchBox.UpdateAgent.exe"
$updateAgentBinaryPath = '"' + $updateAgent + '" --root "' + $InstallRoot + '" --service-name "' + $ServiceName + '" --health-url "' + $HealthUrl.AbsoluteUri + '"'
if (-not $updateAgentService) {
    New-Service -Name $updateAgentServiceName -BinaryPathName $updateAgentBinaryPath -StartupType Automatic -DisplayName $updateAgentServiceName | Out-Null
}
Set-BranchBoxServiceConfiguration -Name $updateAgentServiceName -BinaryPath $updateAgentBinaryPath -Account "LocalSystem"
sc.exe failure $updateAgentServiceName reset= 86400 actions= restart/5000/restart/15000/restart/60000 | Out-Null
if ($LASTEXITCODE -ne 0) { throw "UpdateAgent recovery seçenekleri ayarlanamadı." }
Start-Service -Name $updateAgentServiceName

Write-Host ""
Write-Host "BranchBox kuruldu: $InstallRoot" -ForegroundColor Green
Write-Host "Sonraki adımlar (KUTU-REHBERI.md §7.6):"
Write-Host "  - Bulutta kutu Enrolled/Active görünmeli (token kayıttan sonra identity/ altından silinir)."
Write-Host "  - Yönetilen ya da elle kurulmuş sertifika gelene kadar kutu kendinden imzalı geçici sertifika"
Write-Host "    sunar (identity/lan-cert/bootstrap); terminal tarayıcıları bu sürede uyarı gösterir."
Write-Host "  - BitLocker durumu: manage-bde -status $([System.IO.Path]::GetPathRoot($InstallRoot))"
