param(
    [Parameter(Mandatory = $true)][string]$DistributionPath,
    [Parameter(Mandatory = $true)][string]$InstallRoot,
    [Parameter(Mandatory = $true)][string]$PackagePath,
    [Parameter(Mandatory = $true)][string]$ConfigurationPath,
    # Dosya adı manifestteki signingKeyId olmalıdır (ör. release-2026.pem -> "release-2026").
    [Parameter(Mandatory = $true)][string]$SigningKeyPath,
    [string]$EnrollmentTokenPath,
    [Uri]$HealthUrl = "https://127.0.0.1:8443/health",
    [string]$ServiceName = "Restaurant BranchBox"
)

$ErrorActionPreference = "Stop"
$DistributionPath = [System.IO.Path]::GetFullPath($DistributionPath)
$InstallRoot = [System.IO.Path]::GetFullPath($InstallRoot)
$PackagePath = [System.IO.Path]::GetFullPath($PackagePath)
$ConfigurationPath = [System.IO.Path]::GetFullPath($ConfigurationPath)
$SigningKeyPath = [System.IO.Path]::GetFullPath($SigningKeyPath)
if ($EnrollmentTokenPath) {
    $EnrollmentTokenPath = [System.IO.Path]::GetFullPath($EnrollmentTokenPath)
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

$toolsPath = Join-Path $InstallRoot "tools"
$configPath = Join-Path $InstallRoot "config"
$bootstrapperToolsPath = Join-Path $toolsPath "bootstrapper"
$updaterToolsPath = Join-Path $toolsPath "updater"
$writableServicePaths = @((Join-Path $InstallRoot "data"), (Join-Path $InstallRoot "identity"), (Join-Path $InstallRoot "logs"))
$signingKeysPath = Join-Path $configPath "update-keys"
foreach ($directory in @($InstallRoot, $toolsPath, $bootstrapperToolsPath, $updaterToolsPath, $configPath, $signingKeysPath, (Join-Path $InstallRoot "state"), (Join-Path $InstallRoot "backups"), (Join-Path $InstallRoot "releases")) + $writableServicePaths) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
}

$service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($service -and $service.Status -ne "Stopped") {
    Stop-Service -Name $ServiceName
}

Copy-Item (Join-Path $DistributionPath "tools/bootstrapper/*") $bootstrapperToolsPath -Recurse -Force
Copy-Item (Join-Path $DistributionPath "tools/updater/*") $updaterToolsPath -Recurse -Force
$installedConfiguration = Join-Path $configPath "appsettings.json"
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

if (-not [System.Diagnostics.EventLog]::SourceExists("Restaurant BranchBox")) {
    New-EventLog -LogName Application -Source "Restaurant BranchBox"
}

$bootstrapper = Join-Path $toolsPath "bootstrapper/Restaurant.BranchBox.Bootstrapper.exe"
$binaryPath = '"' + $bootstrapper + '" --root "' + $InstallRoot + '"'
if (-not $service) {
    New-Service -Name $ServiceName -BinaryPathName $binaryPath -StartupType Automatic -DisplayName "Restaurant BranchBox" | Out-Null
} else {
    sc.exe config $ServiceName binPath= $binaryPath start= auto | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Servis yapılandırması güncellenemedi." }
}
sc.exe config $ServiceName obj= "NT AUTHORITY\LocalService" password= "" | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Servis hesabı LocalService olarak ayarlanamadı." }
sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/15000/restart/60000 | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Servis recovery seçenekleri ayarlanamadı." }

$readAcl = Get-Acl $InstallRoot
$readRule = New-Object System.Security.AccessControl.FileSystemAccessRule(
    "NT AUTHORITY\LOCAL SERVICE",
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
        "NT AUTHORITY\LOCAL SERVICE",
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
    @{ Principal = "NT AUTHORITY\LOCAL SERVICE"; Rights = "Modify" },
    @{ Principal = "NT AUTHORITY\SYSTEM"; Rights = "FullControl" },
    @{ Principal = "BUILTIN\Administrators"; Rights = "FullControl" }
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
& $updater apply --package $PackagePath --root $InstallRoot --service-name $ServiceName --health-url $HealthUrl.AbsoluteUri
if ($LASTEXITCODE -ne 0) { throw "İlk BranchBox kurulumu başarısız oldu." }
