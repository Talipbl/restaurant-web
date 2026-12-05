# Chromium tabanlı tarayıcılar "*.localhost" gibi ikinci seviye wildcard sertifikayı REDDEDER
# (ERR_CERT_COMMON_NAME_INVALID). Bu yüzden dev sertifikası her kiracı subdomain'i için AÇIK bir
# SAN listeler; yeni dev kiracısının slug'ını -TenantSlugs'a ekleyip script'i yeniden çalıştırın.
#
# PEM kullanılır, pfx değil: Kestrel (appsettings.Development.json) ve vite (vite.config.ts) aynı
# çifti okur; mkcert'in .pfx'i Node'un (OpenSSL 3.x) desteklemediği eski PKCS12 şifrelemesini kullanır.
param(
    [string[]] $TenantSlugs = @('yildiz-restoran', 'talip', 'talip-2', 'yalcin', 'restoranta', 'cigerci-mehmet-usta')
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

$certHosts = @('localhost', '127.0.0.1', '::1') + ($TenantSlugs | ForEach-Object { "$_.localhost" })

Write-Host "Sertifika şu host'lar için üretiliyor: $($certHosts -join ', ')" -ForegroundColor Green
mkcert -cert-file localhost-dev.pem -key-file localhost-dev-key.pem @certHosts

if ($LASTEXITCODE -ne 0) {
    Write-Error "mkcert başarısız oldu. 'mkcert -install' çalıştırıldığından emin olun."
    exit $LASTEXITCODE
}

Write-Host "Tamamlandı: localhost-dev.pem / localhost-dev-key.pem" -ForegroundColor Green
Write-Host "Yeni bir kiracı eklediğinizde: .\generate-dev-cert.ps1 -TenantSlugs @('yildiz-restoran', '...', 'yeni-kiracı')" -ForegroundColor Yellow
