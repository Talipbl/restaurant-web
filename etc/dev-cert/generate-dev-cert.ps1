# bkz. FED-157/FED-163 - Chromium (ve Chrome/Edge) "*.localhost" gibi ikinci seviye wildcard
# sertifikaları REDDEDİYOR (canlı doğrulandı: ERR_CERT_COMMON_NAME_INVALID, mkcert'in kendi
# uyarısı da bunu söylüyor). Bu yüzden dev sertifikası wildcard DEĞİL, her kiracı subdomain'i
# için AÇIK bir SAN girişi listeler. Yeni bir dev kiracısı eklediğinizde bu script'i o kiracının
# slug'ını -TenantSlugs listesine ekleyerek yeniden çalıştırın.
#
# PEM formatı (pfx/PKCS12 DEĞİL) kullanılıyor: Kestrel (appsettings.Development.json'daki
# Kestrel:Certificates:Default:Path/KeyPath) ve vite (restaurant-web-ui/vite.config.ts) AYNI
# sertifika çiftini okuyor. mkcert'in ürettiği .pfx, Node'un (OpenSSL 3.x) artık desteklemediği
# "legacy" bir PKCS12 şifrelemesi kullanıyor (canlı test: vite "Unsupported PKCS12 PFX data"
# ile patladı) - PEM bu uyumsuzluğu tamamen ortadan kaldırıyor.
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
