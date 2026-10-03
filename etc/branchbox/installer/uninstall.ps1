#Requires -Version 5.1
# Kutu kaldırma. UNINSTALL.cmd çift tıkla bu betiği çalıştırır; parametre almaz, açık onay ister.
# Yalnız güvenli kaldırma yapılır (uninstall-service.ps1 varsayılan kipi): servisler ve güvenlik
# duvarı kuralı silinir; kurulum klasöründeki veri, kimlik, ayar, yedekler ve veritabanı kalır.
# Windows PowerShell 5.1 ile çalışır: dosya UTF-8 BOM'lu kalmalıdır.

$ErrorActionPreference = "Stop"
$paketKoku = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot "common.ps1")

$subeAyarYolu = Join-Path $paketKoku "branch-settings.json"
$servisAdlari = @("Restaurant BranchBox", "Restaurant BranchBox UpdateAgent")

if (-not (Test-KurulumYonetici)) {
    Write-Host "Kaldırma yönetici yetkisi ister. Windows izin penceresi açılıyor..."
    try {
        Start-Process -FilePath (Join-Path $paketKoku "UNINSTALL.cmd") -Verb RunAs | Out-Null
        Write-Host "Kaldırma yönetici penceresinde devam ediyor; bu pencereyi kapatabilirsiniz."
        exit 0
    } catch {
        Write-Host "[HATA] Yönetici izni verilmedi; hiçbir şey değişmedi." -ForegroundColor Red
        exit 5
    }
}

Set-KurulumLog -Yol (Join-Path $paketKoku ("uninstall-{0}.log" -f (Get-Date -Format "yyyyMMdd-HHmmss")))
Write-KurulumSatiri "Restaurant BranchBox kaldırma - $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') - $env:COMPUTERNAME"

# Kurulum klasörü yalnız neyin korunacağını söylemek için okunur; kaldırma onu gerektirmez.
$kurulumKlasoru = $null
if (Test-Path -LiteralPath $subeAyarYolu -PathType Leaf) {
    try {
        $kurulumKlasoru = [string](Get-Content -LiteralPath $subeAyarYolu -Raw -Encoding UTF8 | ConvertFrom-Json).Installation.InstallRoot
    } catch {
        # İstisna metni gösterilmez: 5.1 bu hatada JSON'un tamamını (parola dahil) mesaja koyar.
        $kurulumKlasoru = $null
    }
}
$klasorMetni = if ($kurulumKlasoru) { $kurulumKlasoru } else { "kurulum klasörü (branch-settings.json okunamadı)" }

$kurulu = @($servisAdlari | Where-Object { Get-Service -Name $_ -ErrorAction SilentlyContinue })
if ($kurulu.Count -eq 0) {
    Write-KurulumSatiri ""
    Write-KurulumSatiri "Bu makinede kurulu Restaurant BranchBox servisi yok; kaldırılacak bir şey bulunmadı."
    Write-KurulumSatiri "Log: $script:KurulumLogYolu"
    exit 0
}

Write-KurulumSatiri ""
Write-KurulumSatiri "Bu işlem şunları yapar:" -Renk Yellow
Write-KurulumSatiri "  - Servisleri durdurup kaldırır: $($kurulu -join ', ')"
Write-KurulumSatiri "  - Kutunun LAN portundaki güvenlik duvarı kuralını siler."
Write-KurulumSatiri "  - Bu andan itibaren ŞUBEDEKİ TERMİNALLER KUTUYA BAĞLANAMAZ, kutu üzerinden satış durur." -Renk Yellow
Write-KurulumSatiri "Korunanlar: $klasorMetni altındaki veri, kimlik, ayar, yedekler ve loglar; SQL veritabanı."
Write-KurulumSatiri ""
$cevap = Read-Host "Devam etmek için EVET yazıp Enter'a basın (vazgeçmek için yalnız Enter)"
Add-Content -LiteralPath $script:KurulumLogYolu -Value "Onay cevabı: '$cevap'" -Encoding UTF8
if ($cevap.Trim().ToUpperInvariant() -ne "EVET") {
    Write-KurulumSatiri "Vazgeçildi; hiçbir şey değişmedi." -Renk Green
    Write-KurulumSatiri "Log: $script:KurulumLogYolu"
    exit 0
}

Write-KurulumAdimi -No 1 -Toplam 2 -Baslik "Servisler ve güvenlik duvarı kuralı kaldırılıyor"
$cikisKodu = Invoke-KurulumAltBetigi -Betik (Join-Path $PSScriptRoot "uninstall-service.ps1")
if ($cikisKodu -ne 0) {
    Write-KurulumSatiri ""
    Write-KurulumSatiri "KALDIRMA TAMAMLANMADI (çıkış kodu $cikisKodu). Sebep yukarıdaki satırlardadır." -Renk Red
    Write-KurulumSatiri "Sonraki adım: sebebi düzeltip UNINSTALL.cmd'yi yeniden çalıştırın; işlem tekrar edilebilir."
    Write-KurulumSatiri "Log: $script:KurulumLogYolu"
    exit 1
}

Write-KurulumAdimi -No 2 -Toplam 2 -Baslik "Doğrulama"
$kalan = @($servisAdlari | Where-Object { Get-Service -Name $_ -ErrorAction SilentlyContinue })
$kural = Get-NetFirewallRule -Name "RestaurantBranchBox-Https" -ErrorAction SilentlyContinue
if ($kalan.Count -eq 0 -and -not $kural) {
    Write-KurulumTamam "Servisler ve güvenlik duvarı kuralı kaldırıldı."
} else {
    Write-KurulumHata "Kalanlar: $((@($kalan) + @($(if ($kural) { 'güvenlik duvarı kuralı' }))) -join ', ')"
    Write-KurulumSatiri "Sonraki adım: makineyi yeniden başlatıp UNINSTALL.cmd'yi tekrar çalıştırın." -Renk Red
    exit 1
}

Write-KurulumSatiri ""
Write-KurulumSatiri "KALDIRMA TAMAMLANDI." -Renk Green
Write-KurulumSatiri "Yeniden kurmak için: INSTALL.cmd (kimlik ve veriler korunduğu için kutu aynı kimlikle döner)."
Write-KurulumSatiri "Log: $script:KurulumLogYolu"
exit 0
