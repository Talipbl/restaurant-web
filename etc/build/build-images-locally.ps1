param ($version='latest', $UiRepoPath = (Join-Path $PSScriptRoot "../../../restaurant-web-ui"))

$ErrorActionPreference = "Stop"

$currentFolder = $PSScriptRoot
$slnFolder = Join-Path $currentFolder "../../"
$appFolder = Join-Path $slnFolder "Restaurant.Web"
$wwwrootAppFolder = Join-Path $appFolder "wwwroot/app"

# bkz. FED-158/FED-159 - React (restaurant-web-ui) ayrı bir git deposu; `/app` altında same-origin
# servis edilmesi için dist çıktısı wwwroot/app'e kopyalanır. Bu kopyalama ADIMI, backend'in
# `dotnet publish`'inden ÖNCE tamamlanmış olmalı: .NET'in MapStaticAssets() API'si (bkz.
# WebModule.cs'teki MapAbpStaticAssets()) derleme zamanında bir static-web-assets manifesti
# üretir - publish'ten SONRA eklenen dosyalar bu manifestte yer almaz ve sessizce "görünmez" kalır
# (404 değil, 200 + yanlış içerik - FED-158'de canlı doğrulanan bir tuzak). Bu script'teki adım
# sırası (UI build → kopyala → dotnet publish) bilinçlidir, DEĞİŞTİRİLMEMELİDİR.
if (-not (Test-Path $UiRepoPath)) {
    Write-Error "React (restaurant-web-ui) deposu bulunamadı: $UiRepoPath`nBu makinede restaurant-web ile restaurant-web-ui kardeş klasörler değilse -UiRepoPath parametresiyle yol belirtin."
    exit 1
}
$UiRepoPath = (Resolve-Path $UiRepoPath).Path

Write-Host "********* BUILDING React UI *********" -ForegroundColor Green
Push-Location $UiRepoPath
try {
    $uiCommit = (git rev-parse --short HEAD).Trim()
    $uiDirty = (git status --porcelain)
    if ($uiDirty) {
        Write-Warning "restaurant-web-ui'de commit'lenmemiş değişiklikler var - build bunları içerecek, version.json yine de yalnızca son commit'i işaretleyecek."
    }

    npm ci
    if ($LASTEXITCODE -ne 0) { throw "npm ci başarısız oldu (exit $LASTEXITCODE)" }

    npm run build
    if ($LASTEXITCODE -ne 0) { throw "npm run build başarısız oldu (exit $LASTEXITCODE)" }
}
finally {
    Pop-Location
}

Write-Host "********* COPYING UI build output to wwwroot/app *********" -ForegroundColor Green
if (Test-Path $wwwrootAppFolder) {
    Remove-Item $wwwrootAppFolder -Recurse -Force
}
New-Item -ItemType Directory -Path $wwwrootAppFolder -Force | Out-Null
Copy-Item (Join-Path $UiRepoPath "dist/*") $wwwrootAppFolder -Recurse -Force

# bkz. FED-159 kabul kriteri - hangi UI commit'inin hangi backend commit'iyle deploy edildiği
# çalışma zamanında izlenebilir olmalı. /app/version.json üzerinden okunabilir.
$backendCommit = (git -C $slnFolder rev-parse --short HEAD).Trim()
[ordered]@{
    uiCommit      = $uiCommit
    uiDirty       = [bool]$uiDirty
    backendCommit = $backendCommit
    builtAtUtc    = (Get-Date).ToUniversalTime().ToString("o")
} | ConvertTo-Json | Set-Content (Join-Path $wwwrootAppFolder "version.json")

Write-Host "********* BUILDING Application *********" -ForegroundColor Green
Set-Location $appFolder
dotnet publish -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

docker build -f Dockerfile.local -t restaurant/web:$version .
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

### ALL COMPLETED
Write-Host "********* COMPLETED (UI: $uiCommit, Backend: $backendCommit) *********" -ForegroundColor Green
Set-Location $currentFolder
exit $LASTEXITCODE
