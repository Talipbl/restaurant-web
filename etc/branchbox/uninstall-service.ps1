param(
    [string]$InstallRoot,
    [switch]$RemoveApplicationFiles,
    [string]$ServiceName = "Restaurant BranchBox"
)

$ErrorActionPreference = "Stop"
$service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($service) {
    if ($service.Status -ne "Stopped") {
        Stop-Service -Name $ServiceName -Force
    }
    sc.exe delete $ServiceName | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Servis silinemedi: $ServiceName" }
} else {
    Write-Host "Servis zaten kurulu değil: $ServiceName"
}

if ($RemoveApplicationFiles) {
    if ([string]::IsNullOrWhiteSpace($InstallRoot)) {
        throw "RemoveApplicationFiles için InstallRoot zorunludur."
    }

    $InstallRoot = [System.IO.Path]::GetFullPath($InstallRoot)
    $installRootWithSeparator = [System.IO.Path]::TrimEndingDirectorySeparator($InstallRoot) + [System.IO.Path]::DirectorySeparatorChar
    if ($InstallRoot -eq [System.IO.Path]::GetPathRoot($InstallRoot)) {
        throw "Sürücü kökü uygulama kaldırma hedefi olamaz: $InstallRoot"
    }

    $targets = @(
        (Join-Path $InstallRoot "releases"),
        (Join-Path $InstallRoot "tools"),
        (Join-Path $InstallRoot "state"),
        (Join-Path $InstallRoot "active-release.json")
    )
    foreach ($target in $targets) {
        $fullTarget = [System.IO.Path]::GetFullPath($target)
        if (-not $fullTarget.StartsWith($installRootWithSeparator, [System.StringComparison]::OrdinalIgnoreCase)) {
            throw "Uygulama kaldırma hedefi kurulum kökünün dışında: $fullTarget"
        }

        if (Test-Path -LiteralPath $fullTarget) {
            Remove-Item -LiteralPath $fullTarget -Recurse -Force
        }
    }

    Write-Host "Uygulama dosyaları kaldırıldı. data, config, identity, backups ve logs korundu." -ForegroundColor Green
} else {
    Write-Host "Servis kaldırıldı. Kurulum kökü ve tüm dosyalar korunmuştur." -ForegroundColor Green
}
