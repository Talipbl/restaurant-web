#Requires -Version 7.0
<#
.SYNOPSIS
    Başlangıç aktarımı ölçüm örnekleyicisi (YALNIZ GELİŞTİRME/ÖLÇÜM, REST-323).

.DESCRIPTION
    Aktarım sürerken dört tür örneği tek bir CSV dosyasına yazar:
      - process   : kutu sürecinin belleği ve CPU'su (varsayılan 2 sn'de bir)
      - status    : kutunun durum ucunun yanıt süresi (varsayılan 10 sn'de bir)
      - heartbeat : buluttaki son heartbeat zamanı, LastSeenAt (varsayılan 5 sn'de bir)
      - progress  : buluttaki aktarım ilerlemesi, BootstrapRun* alanları (heartbeat ile aynı sorgu)

    Yalnız okur: kutu sürecine, kutu ucuna ve bulut veritabanına yazmaz. Kutu süreci her örnekte adıyla
    yeniden bulunur; öldürülüp yeniden başlatılan süreç yeni ProcessId ile görünür, süreç yokken
    process satırı boş değerle yazılır. Zamanlar UTC'dir.

    Örnekleyiciler ayrı iş parçacıklarında koşar: asılı kalan bir durum isteği bellek örneklerini
    geciktirmez.

.EXAMPLE
    pwsh -File etc/volume-seed/measure-bootstrap.ps1 -DurationSeconds 60 -OutputDirectory artifacts/rest323/dryrun

.EXAMPLE
    pwsh -File etc/volume-seed/measure-bootstrap.ps1 -OutputDirectory artifacts/rest323/tipikA -CloudDatabase RestaurantWeb_REST323_Tipik
    (süresiz; Ctrl+C ile durur)
#>
[CmdletBinding()]
param(
    # 0: Ctrl+C'ye kadar çalışır.
    [int] $DurationSeconds = 0,
    [Parameter(Mandatory)] [string] $OutputDirectory,
    [string] $ProcessName = 'Restaurant.BranchBox',
    [string] $StatusUrl = 'https://localhost:8443/api/branchbox/status',
    [string] $CloudServer = 'localhost',
    [string] $CloudDatabase = 'RestaurantWeb',
    # Boşsa en son heartbeat gönderen kutu izlenir.
    [string] $BoxId = '',
    [int] $ProcessIntervalSeconds = 2,
    [int] $StatusIntervalSeconds = 10,
    [int] $CloudIntervalSeconds = 5,
    [int] $StatusTimeoutSeconds = 30
)

$ErrorActionPreference = 'Stop'

if ($BoxId -and -not [Guid]::TryParse($BoxId, [ref] [Guid]::Empty)) {
    throw "BoxId bir GUID değil: $BoxId"
}
if (-not (Get-Command sqlcmd -ErrorAction SilentlyContinue)) {
    throw 'sqlcmd bulunamadı; bulut örnekleri okunamaz.'
}

New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$csvPath = Join-Path (Resolve-Path $OutputDirectory) ("bootstrap-samples-{0:yyyyMMdd-HHmmss}.csv" -f [DateTime]::UtcNow)

$columns = @(
    'TimestampUtc', 'Kind',
    'ProcessId', 'WorkingSetMB', 'PrivateMB', 'CpuSeconds', 'CpuPercent',
    'StatusMs', 'HttpStatus', 'Error',
    'BoxId', 'LastSeenAt', 'RunStatus', 'AppliedSectionCount', 'AppliedRecordCount', 'CurrentSection', 'LastAppliedAt'
)

# Üç iş parçacığı aynı dosyaya yazar; senkronize yazıcı satırları karıştırmaz.
$stream = [System.IO.StreamWriter]::new($csvPath, $false, [System.Text.UTF8Encoding]::new($false))
$stream.AutoFlush = $true
$writer = [System.IO.TextWriter]::Synchronized($stream)
$writer.WriteLine(($columns -join ','))

$deadline = if ($DurationSeconds -gt 0) { [DateTime]::UtcNow.AddSeconds($DurationSeconds) } else { [DateTime]::MaxValue }

# Her örnekleyici bir sözlük üretir; eksik kolonlar boş kalır, virgül ve tırnak kaçışlanır.
$writeRow = {
    param($writer, $columns, [hashtable] $row)
    $cells = foreach ($c in $columns) {
        $v = $row[$c]
        if ($null -eq $v) { '' }
        else {
            $s = [string]$v
            if ($s -match '[",\r\n]') { '"' + $s.Replace('"', '""') + '"' } else { $s }
        }
    }
    $writer.WriteLine(($cells -join ','))
}.ToString()

$processSampler = {
    $write = [scriptblock]::Create($using:writeRow)
    $writer = $using:writer; $columns = $using:columns
    $previous = $null
    $cores = [Environment]::ProcessorCount
    while ([DateTime]::UtcNow -lt $using:deadline) {
        $now = [DateTime]::UtcNow
        $row = @{ TimestampUtc = $now.ToString('o'); Kind = 'process' }
        $p = Get-Process -Name $using:ProcessName -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($p) {
            try {
                $cpu = $p.TotalProcessorTime.TotalSeconds
                $row.ProcessId = $p.Id
                $row.WorkingSetMB = [Math]::Round($p.WorkingSet64 / 1MB, 1)
                $row.PrivateMB = [Math]::Round($p.PrivateMemorySize64 / 1MB, 1)
                $row.CpuSeconds = [Math]::Round($cpu, 2)
                if ($previous -and $previous.Id -eq $p.Id) {
                    $elapsed = ($now - $previous.At).TotalSeconds
                    if ($elapsed -gt 0) {
                        $row.CpuPercent = [Math]::Round(100 * ($cpu - $previous.Cpu) / ($elapsed * $cores), 1)
                    }
                }
                $previous = @{ Id = $p.Id; Cpu = $cpu; At = $now }
            }
            catch { $row.Error = $_.Exception.Message; $previous = $null }
        }
        else {
            $row.Error = 'process-not-found'
            $previous = $null
        }
        & $write $writer $columns $row
        Start-Sleep -Seconds $using:ProcessIntervalSeconds
    }
}

$statusSampler = {
    $write = [scriptblock]::Create($using:writeRow)
    $writer = $using:writer; $columns = $using:columns
    while ([DateTime]::UtcNow -lt $using:deadline) {
        $row = @{ TimestampUtc = [DateTime]::UtcNow.ToString('o'); Kind = 'status' }
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        try {
            $response = Invoke-WebRequest -Uri $using:StatusUrl -SkipCertificateCheck -SkipHttpErrorCheck `
                -TimeoutSec $using:StatusTimeoutSeconds -UseBasicParsing
            $row.HttpStatus = [int]$response.StatusCode
        }
        catch { $row.Error = $_.Exception.Message }
        $sw.Stop()
        $row.StatusMs = $sw.ElapsedMilliseconds
        & $write $writer $columns $row
        $wait = $using:StatusIntervalSeconds * 1000 - $sw.ElapsedMilliseconds
        if ($wait -gt 0) { Start-Sleep -Milliseconds $wait }
    }
}

$cloudSampler = {
    $write = [scriptblock]::Create($using:writeRow)
    $writer = $using:writer; $columns = $using:columns
    $filter = if ($using:BoxId) { "Id = '$($using:BoxId)'" } else { 'LastSeenAt IS NOT NULL' }
    $query = @"
SET NOCOUNT ON;
SELECT TOP 1
    CONVERT(varchar(36), Id),
    ISNULL(CONVERT(varchar(33), LastSeenAt, 126), ''),
    ISNULL(CONVERT(varchar(11), BootstrapRunStatus), ''),
    BootstrapRunAppliedSectionCount,
    BootstrapRunAppliedRecordCount,
    ISNULL(BootstrapRunCurrentSectionName, ''),
    ISNULL(CONVERT(varchar(33), BootstrapRunLastAppliedAt, 126), '')
FROM Devices_BranchBoxes
WHERE IsDeleted = 0 AND $filter
ORDER BY LastSeenAt DESC;
"@
    while ([DateTime]::UtcNow -lt $using:deadline) {
        $at = [DateTime]::UtcNow.ToString('o')
        $output = & sqlcmd -S $using:CloudServer -E -C -d $using:CloudDatabase -h -1 -W -s '|' -b -Q $query 2>&1
        $line = @($output | Where-Object { "$_".Trim() }) | Select-Object -First 1
        if ($LASTEXITCODE -ne 0 -or -not $line) {
            $message = if ($LASTEXITCODE -ne 0) { ($output -join ' ').Trim() } else { 'box-not-found' }
            & $write $writer $columns @{ TimestampUtc = $at; Kind = 'heartbeat'; Error = $message }
        }
        else {
            $f = "$line".Split('|')
            & $write $writer $columns @{ TimestampUtc = $at; Kind = 'heartbeat'; BoxId = $f[0]; LastSeenAt = $f[1] }
            & $write $writer $columns @{
                TimestampUtc = $at; Kind = 'progress'; BoxId = $f[0]; RunStatus = $f[2]
                AppliedSectionCount = $f[3]; AppliedRecordCount = $f[4]; CurrentSection = $f[5]; LastAppliedAt = $f[6]
            }
        }
        Start-Sleep -Seconds $using:CloudIntervalSeconds
    }
}

Write-Host "Örnekler: $csvPath"
Write-Host ("Süre: {0}" -f ($(if ($DurationSeconds -gt 0) { "$DurationSeconds sn" } else { 'Ctrl+C ile durana kadar' })))

$jobs = @(
    Start-ThreadJob -Name 'process' -ScriptBlock $processSampler
    Start-ThreadJob -Name 'status' -ScriptBlock $statusSampler
    Start-ThreadJob -Name 'cloud' -ScriptBlock $cloudSampler
)

try {
    $jobs | Wait-Job | Out-Null
    # Örnekleyicinin hatası (ör. sqlcmd yolu) burada görünür; CSV'yi yarıda bırakan sebep budur.
    foreach ($job in $jobs) {
        foreach ($e in $job.ChildJobs[0].Error) { Write-Warning "$($job.Name): $e" }
    }
}
finally {
    $jobs | Stop-Job -ErrorAction SilentlyContinue
    $jobs | Remove-Job -Force -ErrorAction SilentlyContinue
    $writer.Dispose()
    Write-Host "Bitti: $csvPath"
}
