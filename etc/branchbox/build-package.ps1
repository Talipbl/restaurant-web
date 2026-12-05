param(
    [Parameter(Mandatory = $true)][string]$Version,
    [Parameter(Mandatory = $true)][string]$PrivateKeyPath,
    [Parameter(Mandatory = $true)][string]$SigningKeyId,
    [string]$RuntimeIdentifier = "win-x64",
    [string]$MinimumCurrentVersion,
    [string]$MaximumCurrentVersion,
    [string[]]$RollbackSchemaVersions = @(),
    # Kutunun güvendiği açık anahtarlar (spec 0019): payload/trusted-keys altına girer; kutu sağlıklı
    # güncellemeden sonra eksik olanları config/update-keys'e ekler. Anahtar değişimi böyle yürür.
    [string]$TrustedKeysDirectory = "",
    [string]$UiRepoPath = (Join-Path $PSScriptRoot "../../../restaurant-web-ui"),
    [string]$OutputDirectory = (Join-Path $PSScriptRoot "../../artifacts/branchbox")
)

$ErrorActionPreference = "Stop"
$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "../.."))
$branchBoxProject = Join-Path $repositoryRoot "apps/Restaurant.BranchBox/Restaurant.BranchBox.csproj"
$updaterProject = Join-Path $repositoryRoot "apps/Restaurant.BranchBox.Updater/Restaurant.BranchBox.Updater.csproj"
$bootstrapperProject = Join-Path $repositoryRoot "apps/Restaurant.BranchBox.Bootstrapper/Restaurant.BranchBox.Bootstrapper.csproj"
$updateAgentProject = Join-Path $repositoryRoot "apps/Restaurant.BranchBox.UpdateAgent/Restaurant.BranchBox.UpdateAgent.csproj"
$branchBoxAppPath = Join-Path $repositoryRoot "apps/Restaurant.BranchBox/wwwroot/app"
# Göreli yollar PowerShell konumuna ($PWD) göre çözülür. [IO.Path]::GetFullPath sürecin .NET
# dizinine bakar; `cd` onu değiştirmez (PowerShell System32'de açıldıysa yol oraya gider).
$UiRepoPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($UiRepoPath)
$OutputDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$PrivateKeyPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($PrivateKeyPath)

function Assert-SelfContainedPublish {
    param(
        [Parameter(Mandatory = $true)][string]$PublishPath,
        [Parameter(Mandatory = $true)][string]$ExecutableName,
        [Parameter(Mandatory = $true)][string]$ComponentName
    )

    foreach ($requiredFile in @($ExecutableName, "hostfxr.dll", "hostpolicy.dll", "coreclr.dll")) {
        $requiredPath = Join-Path $PublishPath $requiredFile
        if (-not (Test-Path -LiteralPath $requiredPath -PathType Leaf)) {
            throw "$ComponentName self-contained publish doğrulamasından geçemedi; eksik dosya: $requiredFile"
        }
    }

    $sizeBytes = (Get-ChildItem -LiteralPath $PublishPath -File -Recurse | Measure-Object -Property Length -Sum).Sum
    Write-Host "$ComponentName self-contained publish doğrulandı: $([Math]::Round($sizeBytes / 1MB, 1)) MB"
}

if (-not (Test-Path -LiteralPath $UiRepoPath)) { throw "UI deposu bulunamadı: $UiRepoPath" }
if (-not (Test-Path -LiteralPath $PrivateKeyPath)) { throw "İmzalama anahtarı bulunamadı: $PrivateKeyPath" }
if (-not $RuntimeIdentifier.StartsWith("win-", [System.StringComparison]::OrdinalIgnoreCase)) {
    throw "BranchBox Windows Service paketi için Windows runtime kimliği zorunludur: $RuntimeIdentifier"
}

$latestMigration = Get-ChildItem (Join-Path $repositoryRoot "persistence/Restaurant.Persistence/Migrations") -Filter "*.cs" |
    Where-Object { $_.Name -notlike "*.Designer.cs" -and $_.Name -ne "WebDbContextModelSnapshot.cs" } |
    Sort-Object Name |
    Select-Object -Last 1
if (-not $latestMigration) { throw "Hedef migration bulunamadı." }
$targetSchemaVersion = [System.IO.Path]::GetFileNameWithoutExtension($latestMigration.Name)

$workPath = Join-Path ([System.IO.Path]::GetTempPath()) ("restaurant-branchbox-package-" + [Guid]::NewGuid().ToString("N"))
$payloadPath = Join-Path $workPath "payload"
$manifestPath = Join-Path $workPath "manifest-template.json"
$packagePath = Join-Path $OutputDirectory "Restaurant.BranchBox-$Version-$RuntimeIdentifier.zip"

try {
    New-Item -ItemType Directory -Path $payloadPath -Force | Out-Null
    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

    Push-Location $UiRepoPath
    try {
        $uiDirty = git status --porcelain
        if ($uiDirty) { Write-Warning "UI çalışma ağacı kirli; paket commit dışı değişiklikleri içerecek." }
        npm ci
        if ($LASTEXITCODE -ne 0) { throw "npm ci başarısız oldu." }
        # KUTU build'i (.env.box → VITE_APP_ENV=Box). Düz `npm run build` .env'deki Cloud
        # değerini gömer; bu paket kutuya kurulduğunda isBoxEnvironment() false döner ve
        # kutuya özgü her dal (bağlantı yoklaması, PIN girişi, menü kapsamı) sessizce ölür.
        npm run build:box
        if ($LASTEXITCODE -ne 0) { throw "UI build başarısız oldu." }
    }
    finally { Pop-Location }

    if (Test-Path -LiteralPath $branchBoxAppPath) {
        Remove-Item -LiteralPath $branchBoxAppPath -Recurse -Force
    }
    New-Item -ItemType Directory -Path $branchBoxAppPath -Force | Out-Null
    Copy-Item (Join-Path $UiRepoPath "dist/*") $branchBoxAppPath -Recurse -Force

    $versionJson = [ordered]@{
        uiCommit = (git -C $UiRepoPath rev-parse HEAD).Trim()
        backendCommit = (git -C $repositoryRoot rev-parse HEAD).Trim()
        builtAtUtc = (Get-Date).ToUniversalTime().ToString("o")
    } | ConvertTo-Json
    [System.IO.File]::WriteAllText(
        (Join-Path $branchBoxAppPath "version.json"),
        $versionJson,
        ([System.Text.UTF8Encoding]::new($false)))

    dotnet publish $branchBoxProject -c Release -r $RuntimeIdentifier --self-contained true -o $payloadPath /p:Version=$Version /p:InformationalVersion=$Version /p:IncludeSourceRevisionInInformationalVersion=false /p:ContinuousIntegrationBuild=true /p:Deterministic=true
    if ($LASTEXITCODE -ne 0) { throw "BranchBox publish başarısız oldu." }
    Assert-SelfContainedPublish -PublishPath $payloadPath -ExecutableName "Restaurant.BranchBox.exe" -ComponentName "BranchBox"

    if ($TrustedKeysDirectory) {
        $trustedKeys = @(Get-ChildItem -LiteralPath $TrustedKeysDirectory -Filter "*.pem" -File)
        if ($trustedKeys.Count -eq 0) { throw "Güvenilen anahtar klasöründe .pem yok: $TrustedKeysDirectory" }
        $trustedKeysPayloadPath = Join-Path $payloadPath "trusted-keys"
        New-Item -ItemType Directory -Path $trustedKeysPayloadPath -Force | Out-Null
        foreach ($key in $trustedKeys) {
            if ((Get-Content -LiteralPath $key.FullName -Raw) -match "PRIVATE KEY") {
                throw "Güvenilen anahtar klasöründe özel anahtar var: $($key.Name). Paket oluşturulmadı."
            }
            Copy-Item -LiteralPath $key.FullName -Destination $trustedKeysPayloadPath
        }
    }

    $publishedExecutable = Join-Path $payloadPath "Restaurant.BranchBox.exe"
    $publishedVersion = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($publishedExecutable).ProductVersion
    if ($publishedVersion -ne $Version) {
        throw "BranchBox assembly sürümü paket sürümüyle eşleşmiyor. Beklenen=$Version; Gerçek=$publishedVersion"
    }

    $updaterOutputPath = Join-Path $OutputDirectory "tools/updater"
    if (Test-Path -LiteralPath $updaterOutputPath) {
        Remove-Item -LiteralPath $updaterOutputPath -Recurse -Force
    }
    dotnet publish $updaterProject -c Release -r $RuntimeIdentifier --self-contained true -o $updaterOutputPath /p:Version=$Version /p:InformationalVersion=$Version /p:IncludeSourceRevisionInInformationalVersion=false /p:ContinuousIntegrationBuild=true /p:Deterministic=true
    if ($LASTEXITCODE -ne 0) { throw "Updater publish başarısız oldu." }
    Assert-SelfContainedPublish -PublishPath $updaterOutputPath -ExecutableName "Restaurant.BranchBox.Updater.exe" -ComponentName "Updater"

    $bootstrapperOutputPath = Join-Path $OutputDirectory "tools/bootstrapper"
    if (Test-Path -LiteralPath $bootstrapperOutputPath) {
        Remove-Item -LiteralPath $bootstrapperOutputPath -Recurse -Force
    }
    dotnet publish $bootstrapperProject -c Release -r $RuntimeIdentifier --self-contained true -o $bootstrapperOutputPath /p:Version=$Version /p:InformationalVersion=$Version /p:IncludeSourceRevisionInInformationalVersion=false /p:ContinuousIntegrationBuild=true /p:Deterministic=true
    if ($LASTEXITCODE -ne 0) { throw "Bootstrapper publish başarısız oldu." }
    Assert-SelfContainedPublish -PublishPath $bootstrapperOutputPath -ExecutableName "Restaurant.BranchBox.Bootstrapper.exe" -ComponentName "Bootstrapper"

    # Yetkili güncelleme servisi; updater gibi release DIŞINDA, tools altında.
    $updateAgentOutputPath = Join-Path $OutputDirectory "tools/update-agent"
    if (Test-Path -LiteralPath $updateAgentOutputPath) {
        Remove-Item -LiteralPath $updateAgentOutputPath -Recurse -Force
    }
    dotnet publish $updateAgentProject -c Release -r $RuntimeIdentifier --self-contained true -o $updateAgentOutputPath /p:Version=$Version /p:InformationalVersion=$Version /p:IncludeSourceRevisionInInformationalVersion=false /p:ContinuousIntegrationBuild=true /p:Deterministic=true
    if ($LASTEXITCODE -ne 0) { throw "UpdateAgent publish başarısız oldu." }
    Assert-SelfContainedPublish -PublishPath $updateAgentOutputPath -ExecutableName "Restaurant.BranchBox.UpdateAgent.exe" -ComponentName "UpdateAgent"

    $manifestJson = [ordered]@{
        manifestVersion = 1
        packageId = "restaurant-branchbox"
        version = $Version
        runtimeIdentifier = $RuntimeIdentifier
        # [string] parametre verilmezse "" olur; manifest yalnız null'u "sınır yok" sayar.
        minimumCurrentVersion = $(if ($MinimumCurrentVersion) { $MinimumCurrentVersion } else { $null })
        maximumCurrentVersion = $(if ($MaximumCurrentVersion) { $MaximumCurrentVersion } else { $null })
        targetSchemaVersion = $targetSchemaVersion
        rollbackSchemaVersions = $RollbackSchemaVersions
        payloadSha256 = ("0" * 64)
        publishedAtUtc = (Get-Date).ToUniversalTime().ToString("o")
        signingKeyId = $SigningKeyId
        minimumSyncProtocolVersion = $null
    } | ConvertTo-Json
    [System.IO.File]::WriteAllText(
        $manifestPath,
        $manifestJson,
        ([System.Text.UTF8Encoding]::new($false)))

    dotnet run --project $updaterProject -- create-package `
        --payload $payloadPath `
        --manifest $manifestPath `
        --private-key $PrivateKeyPath `
        --output $packagePath
    if ($LASTEXITCODE -ne 0) { throw "Paket imzalama başarısız oldu." }

    Write-Host "BranchBox paketi hazır: $packagePath" -ForegroundColor Green
}
finally {
    if (Test-Path -LiteralPath $workPath) {
        Remove-Item -LiteralPath $workPath -Recurse -Force
    }
    if (Test-Path -LiteralPath $branchBoxAppPath) {
        Remove-Item -LiteralPath $branchBoxAppPath -Recurse -Force
    }
}
