#Requires -Version 7.0
# Release hattının paket imzalama anahtar çiftini üretir (openssl gerektirmez).
#
#   <OutputDirectory>/<KeyId>.private.pem  -> YALNIZ release ortamında kalır (build-package.ps1 -PrivateKeyPath)
#   <OutputDirectory>/<KeyId>.pem          -> kutulara (install-service.ps1 -SigningKeyPath) ve buluta
#                                             (BranchBox:Releases:SigningKeysPath) dağıtılan AÇIK anahtar
#
# Açık anahtarın dosya adı manifestteki signingKeyId'dir; kutu anahtarı bu adla arar.
param(
    [Parameter(Mandatory = $true)][string]$KeyId,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [ValidateSet(3072, 4096)][int]$KeySize = 3072
)

$ErrorActionPreference = "Stop"

# SigningKeyStore ile aynı kural: keyId bir dosya adıdır, dizin dışına çıkamaz.
if ($KeyId -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$') {
    throw "Geçersiz KeyId: $KeyId (harf/rakam ile başlar; yalnız harf, rakam, '.', '_', '-'; en çok 64 karakter)."
}

$OutputDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "../.."))
if ($OutputDirectory.StartsWith($repositoryRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "Özel anahtar depo içine yazılamaz: $OutputDirectory"
}

$privateKeyPath = Join-Path $OutputDirectory "$KeyId.private.pem"
$publicKeyPath = Join-Path $OutputDirectory "$KeyId.pem"
foreach ($path in @($privateKeyPath, $publicKeyPath)) {
    if (Test-Path -LiteralPath $path) { throw "Dosya zaten var, üzerine yazılmaz: $path" }
}

New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$rsa = [System.Security.Cryptography.RSA]::Create($KeySize)
try {
    $utf8 = [System.Text.UTF8Encoding]::new($false)
    [System.IO.File]::WriteAllText($privateKeyPath, $rsa.ExportPkcs8PrivateKeyPem(), $utf8)
    [System.IO.File]::WriteAllText($publicKeyPath, $rsa.ExportSubjectPublicKeyInfoPem(), $utf8)
}
finally {
    $rsa.Dispose()
}

# Özel anahtar yalnız bu kullanıcıya, SYSTEM'e ve yöneticilere açık kalır.
$acl = Get-Acl -LiteralPath $privateKeyPath
$acl.SetAccessRuleProtection($true, $false)
foreach ($identity in @(
        [System.Security.Principal.WindowsIdentity]::GetCurrent().User,
        [System.Security.Principal.SecurityIdentifier]::new("S-1-5-18"),
        [System.Security.Principal.SecurityIdentifier]::new("S-1-5-32-544"))) {
    $acl.AddAccessRule([System.Security.AccessControl.FileSystemAccessRule]::new($identity, "FullControl", "Allow"))
}
Set-Acl -LiteralPath $privateKeyPath -AclObject $acl

Write-Host "Özel anahtar: $privateKeyPath (release ortamı dışına çıkarmayın)" -ForegroundColor Yellow
Write-Host "Açık anahtar: $publicKeyPath (kutulara ve buluta dağıtın)" -ForegroundColor Green
