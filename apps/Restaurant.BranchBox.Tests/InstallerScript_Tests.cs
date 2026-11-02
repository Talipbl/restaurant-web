using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Shouldly;
using Xunit;

namespace Restaurant.BranchBox.Tests;

/// <summary>
/// Kurulum betiğinin karar fonksiyonları (etc/branchbox/installer/common.ps1). Kutudaki gibi Windows
/// PowerShell 5.1 ile çalıştırılır; düzenek sonucu UTF-8 bir dosyaya yazar, çünkü 5.1'in konsol
/// kodlaması Türkçe metni bozar.
/// </summary>
public class InstallerScript_Tests : IDisposable
{
    private const string BoxId = "11111111-1111-1111-1111-111111111111";
    private const string OtherBoxId = "22222222-2222-2222-2222-222222222222";
    private const string Token = "gizli-token-degeri-7f3a";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "installer-tests-" + Guid.NewGuid().ToString("N"));

    public InstallerScript_Tests()
    {
        Directory.CreateDirectory(_folder);
    }

    [Fact]
    public void Should_Stop_When_Branch_Settings_Conflict_With_Install_File()
    {
        WriteInstallFile("branchbox-install.json");
        File.WriteAllText(Path.Combine(_folder, "branch-settings.json"),
            "{ \"BranchBox\": { \"BoxId\": \"" + OtherBoxId + "\" } }");

        var errors = Run("""
            $dosya = (Read-KurulumDosyasi -Yol (Join-Path $Klasor 'branchbox-install.json')).Dosya
            $sube = Get-Content -LiteralPath (Join-Path $Klasor 'branch-settings.json') -Raw | ConvertFrom-Json
            (Resolve-KurulumKimligi -KurulumDosyasi $dosya -SubeAyari $sube).Hatalar
            """);

        errors.ShouldHaveSingleItem().ShouldContain("BranchBox:BoxId");
        errors[0].ShouldNotContain(OtherBoxId);
    }

    [Fact]
    public void Should_Ask_For_Install_File_When_Identity_Is_Missing()
    {
        var errors = Run("""
            (Resolve-KurulumKimligi -KurulumDosyasi $null -SubeAyari (Get-SubeAyarVarsayilanlari)).Hatalar
            """);

        errors.ShouldHaveSingleItem().ShouldContain("Kurulum dosyasını indir");
    }

    [Fact]
    public void Should_Stop_When_Folder_Has_More_Than_One_Install_File()
    {
        WriteInstallFile("branchbox-install.json");
        WriteInstallFile("branchbox-install (1).json");

        var errors = Run("@((Find-KurulumDosyasi -Klasor $Klasor).Hata)");

        errors.ShouldHaveSingleItem().ShouldContain("birden fazla kurulum dosyası");
    }

    [Fact]
    public void Should_Not_Write_Token_To_Install_Log()
    {
        WriteInstallFile("branchbox-install.json");

        Run("""
            Set-KurulumLog -Yol (Join-Path $Klasor 'install.log')
            Write-KurulumDosyasiOzeti -Dosya (Read-KurulumDosyasi -Yol (Join-Path $Klasor 'branchbox-install.json')).Dosya
            @()
            """);

        var log = File.ReadAllText(Path.Combine(_folder, "install.log"));
        log.ShouldContain(BoxId);
        log.ShouldNotContain(Token);
    }

    [Fact]
    public void Should_Point_To_Box_Screen_For_Terminal_Address()
    {
        var lines = Run("Get-KurulumSonMesaji -KimlikOnceVar $false -KayitBekliyor $true");

        string.Join(" ", lines).ShouldContain("Terminal adresi ve QR kodu bulut kutu ekranındadır");
    }

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }

    private void WriteInstallFile(string name)
    {
        File.WriteAllText(Path.Combine(_folder, name), $$"""
            {
              "formatVersion": 1,
              "tenantId": "33333333-3333-3333-3333-333333333333",
              "organizationUnitId": "44444444-4444-4444-4444-444444444444",
              "boxId": "{{BoxId}}",
              "boxName": "Kadikoy Kutusu",
              "cloudBaseUrl": "https://kiraci.example.com/",
              "enrollmentToken": "{{Token}}",
              "enrollmentTokenExpiresAt": "2026-10-24T10:00:00Z"
            }
            """);
    }

    /// <summary>common.ps1'i yükleyip gövdeyi çalıştırır; gövdenin döndürdüğü metinleri verir.</summary>
    private string[] Run(string body)
    {
        var resultPath = Path.Combine(_folder, "result.json");
        var harness = Path.Combine(_folder, "harness.ps1");
        File.WriteAllText(harness, $$"""
            param([string]$Common, [string]$Klasor, [string]$Sonuc)
            $ErrorActionPreference = 'Stop'
            . $Common
            $cikti = @(& { {{body}} })
            [System.IO.File]::WriteAllText($Sonuc, (ConvertTo-Json -InputObject ([string[]]$cikti) -Compress), (New-Object System.Text.UTF8Encoding($false)))
            """, new UTF8Encoding(true));

        var start = new ProcessStartInfo("powershell.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (var argument in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", harness,
                     "-Common", FindCommonScript(), "-Klasor", _folder, "-Sonuc", resultPath })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEnd();
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        process.ExitCode.ShouldBe(0, error);

        return JsonSerializer.Deserialize<string[]>(File.ReadAllText(resultPath)) ?? [];
    }

    private static string FindCommonScript()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "etc", "branchbox", "installer", "common.ps1");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException("etc/branchbox/installer/common.ps1 depo kökünde bulunamadı.");
    }
}
