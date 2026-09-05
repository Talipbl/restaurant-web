param(
    [string]$ServiceName = "Restaurant BranchBox"
)

$ErrorActionPreference = "Stop"
$service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if (-not $service) {
    Write-Host "Servis zaten kurulu değil: $ServiceName"
    exit 0
}

if ($service.Status -ne "Stopped") {
    Stop-Service -Name $ServiceName -Force
}
sc.exe delete $ServiceName | Out-Null
if ($LASTEXITCODE -ne 0) { throw "Servis silinemedi: $ServiceName" }

Write-Host "Servis kaldırıldı. Kurulum kökü, config, identity ve data korunmuştur." -ForegroundColor Green
