using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Permissions;
using Restaurant.Devices.Rollout;
using Restaurant.Devices.Services;
using Restaurant.Shared.MultiTenancy;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Content;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Restaurant.Devices.Tests.ApplicationServices;

/// <summary>
/// Kurulum dosyası: kurulumun kutunun kimlik değerlerini ve bulut adresini aldığı tek kaynak.
/// Kutu bir kiracıda kurulur, dosyayı host (kiracılar arası) indirir.
/// </summary>
public class HostBranchBoxInstallFile_Tests : DevicesIntegrationTestBase
{
    private const string TenantName = "yildiz";
    private const string RootDomain = "restaurant-web.test";

    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly Guid _branchId = Guid.NewGuid();

    private readonly IHostBranchBoxAppService _hostAppService;
    private readonly IHostBranchBoxReleaseAppService _releaseAppService;
    private readonly BranchBoxManager _boxManager;
    private readonly ICurrentTenant _currentTenant;
    private readonly TestReleasePackages _packages;

    public HostBranchBoxInstallFile_Tests()
    {
        _hostAppService = GetRequiredService<IHostBranchBoxAppService>();
        _releaseAppService = GetRequiredService<IHostBranchBoxReleaseAppService>();
        _boxManager = GetRequiredService<BranchBoxManager>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _packages = new TestReleasePackages(
            GetRequiredService<IOptions<BranchBoxReleaseOptions>>().Value.SigningKeysPath!);

        var configuration = GetRequiredService<IConfiguration>();
        configuration["App:RootDomain"] = RootDomain;
        configuration["App:SelfUrl"] = "https://localhost:44361";
    }

    /// <summary>Test host'unda kiracı yönetimi yok; kiracının adı (alt alan adı) buradan gelir.</summary>
    protected override void ConfigureServices(IServiceCollection services)
    {
        var tenantStore = Substitute.For<ITenantStore>();
        tenantStore.FindAsync(_tenantId).Returns(new TenantConfiguration(_tenantId, TenantName));
        services.Replace(ServiceDescriptor.Singleton(tenantStore));
    }

    [Fact]
    public async Task Should_Return_Identity_CloudAddress_And_Token_For_Pending_Box()
    {
        var boxId = await CreateBoxAsync();

        var file = await DownloadAsync(boxId);

        file.FormatVersion.ShouldBe(BranchBoxInstallFileConsts.FormatVersion);
        file.TenantId.ShouldBe(_tenantId);
        file.OrganizationUnitId.ShouldBe(_branchId);
        file.BoxId.ShouldBe(boxId);
        file.BoxName.ShouldBe("Kutu");
        file.CloudBaseUrl.ShouldBe($"https://{TenantName}.{RootDomain}:44361/");
        file.EnrollmentToken.ShouldNotBeNullOrWhiteSpace();
        file.EnrollmentTokenExpiresAt.ShouldNotBeNull();
        file.EnrollmentTokenExpiresAt.Value.ShouldBeGreaterThan(file.IssuedAt);
    }

    /// <summary>Her indirme yeni token üretir ve öncekini geçersiz kılar; geçerli olan yalnız son dosyadaki.</summary>
    [Fact]
    public async Task Should_Accept_Only_Token_From_Latest_Download()
    {
        var boxId = await CreateBoxAsync();
        var first = await DownloadAsync(boxId);
        var second = await DownloadAsync(boxId);

        var exception = await Should.ThrowAsync<BusinessException>(() =>
            InTenantAsync(() => _boxManager.EnrollAsync(boxId, first.EnrollmentToken!)));
        exception.Code.ShouldBe(DevicesErrorCodes.EnrollmentTokenExpired);

        var (box, _) = await InTenantAsync(() => _boxManager.EnrollAsync(boxId, second.EnrollmentToken!));
        box.Status.ShouldBe(BranchBoxStatus.Enrolled);
    }

    /// <summary>Kutu kurulum paketi genel paketin bütün girdilerini değişmeden taşır, köke kurulum dosyasını ekler.</summary>
    [Fact]
    public async Task Install_Package_Should_Contain_Installer_Entries_And_Install_File()
    {
        var installer = await _packages.BuildInstallerAsync("3.1.0");
        var release = await UploadAsync(installer);
        var boxId = await CreateBoxAsync();

        var package = await DownloadPackageAsync(boxId, release.Id);

        var expected = ReadEntries(installer);
        package.Entries.Keys.Except(new[] { BranchBoxInstallFileConsts.FileName }).OrderBy(x => x)
            .ShouldBe(expected.Keys.OrderBy(x => x));
        foreach (var (name, content) in expected)
        {
            package.Entries[name].ShouldBe(content, name);
        }

        package.InstallFile.BoxId.ShouldBe(boxId);
        package.InstallFile.TenantId.ShouldBe(_tenantId);
        package.InstallFile.OrganizationUnitId.ShouldBe(_branchId);
        package.InstallFile.CloudBaseUrl.ShouldBe($"https://{TenantName}.{RootDomain}:44361/");
        package.InstallFile.EnrollmentToken.ShouldNotBeNullOrWhiteSpace();
        package.FileName.ShouldBe("BranchBox-Installer-Kutu-3.1.0.zip");
    }

    /// <summary>Geri çekilmiş ve kurulum paketi olmayan sürüm listede yok; en yeni yayın başta.</summary>
    [Fact]
    public async Task Installable_Releases_Should_Exclude_Withdrawn_And_List_Newest_First()
    {
        var now = DateTimeOffset.UtcNow;
        var older = await UploadAsync(await _packages.BuildInstallerAsync("3.2.0", publishedAt: now.AddDays(-2)));
        var newer = await UploadAsync(await _packages.BuildInstallerAsync("3.3.0", publishedAt: now.AddDays(-1)));
        var withdrawn = await UploadAsync(await _packages.BuildInstallerAsync("3.4.0", publishedAt: now));
        await UploadAsync(await _packages.BuildAsync("3.5.0", publishedAt: now));
        await WithResultAsync(() => _releaseAppService.WithdrawAsync(withdrawn.Id, new BranchBoxRolloutReasonDto { Reason = "hatalı" }));

        var releases = await WithResultAsync(() => _hostAppService.GetInstallableReleasesAsync());

        releases.Select(x => x.Id).ShouldBe(new[] { newer.Id, older.Id });
    }

    [Fact]
    public async Task Install_Package_Should_Be_Refused_Without_Installable_Release()
    {
        var releaseOnly = await UploadAsync(await _packages.BuildAsync("3.6.0"));
        var boxId = await CreateBoxAsync();

        (await WithResultAsync(() => _hostAppService.GetInstallableReleasesAsync())).ShouldBeEmpty();
        var exception = await Should.ThrowAsync<BusinessException>(() => DownloadPackageAsync(boxId, releaseOnly.Id));

        exception.Code.ShouldBe(DevicesErrorCodes.BranchBoxInstallPackageReleaseUnavailable);
    }

    [Fact]
    public async Task Install_Package_Should_Invalidate_Previous_Token()
    {
        var release = await UploadAsync(await _packages.BuildInstallerAsync("3.7.0"));
        var boxId = await CreateBoxAsync();
        var first = await DownloadPackageAsync(boxId, release.Id);
        var second = await DownloadPackageAsync(boxId, release.Id);

        var exception = await Should.ThrowAsync<BusinessException>(() =>
            InTenantAsync(() => _boxManager.EnrollAsync(boxId, first.InstallFile.EnrollmentToken!)));
        exception.Code.ShouldBe(DevicesErrorCodes.EnrollmentTokenExpired);

        var (box, _) = await InTenantAsync(() => _boxManager.EnrollAsync(boxId, second.InstallFile.EnrollmentToken!));
        box.Status.ShouldBe(BranchBoxStatus.Enrolled);
    }

    /// <summary>Kimliği olan kutu mevcut kimliğiyle yeniden kurulur; dosya da kurulum paketi de token taşımaz.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Should_Not_Carry_Token_For_Enrolled_Box(bool active, bool installPackage)
    {
        var release = installPackage ? await UploadAsync(await _packages.BuildInstallerAsync("3.8.0")) : null;
        var boxId = await CreateBoxAsync();
        await InTenantAsync(async () =>
        {
            var token = await _boxManager.IssueEnrollmentTokenAsync(boxId);
            await _boxManager.EnrollAsync(boxId, token);
            return true;
        });

        if (active)
        {
            using (_currentTenant.Change(_tenantId))
            {
                await BranchBoxTestActivation.ActivateAsync(ServiceProvider, boxId);
            }
        }

        var file = release == null
            ? await DownloadAsync(boxId)
            : (await DownloadPackageAsync(boxId, release.Id)).InstallFile;

        file.BoxId.ShouldBe(boxId);
        file.EnrollmentToken.ShouldBeNull();
        file.EnrollmentTokenExpiresAt.ShouldBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Should_Reject_Download_For_Revoked_Box(bool installPackage)
    {
        var release = installPackage ? await UploadAsync(await _packages.BuildInstallerAsync("3.9.0")) : null;
        var boxId = await CreateBoxAsync();
        await InTenantAsync(() => _boxManager.RevokeAsync(boxId, "kutu iade edildi"));

        var exception = await Should.ThrowAsync<BusinessException>(async () =>
        {
            if (release == null)
            {
                await DownloadAsync(boxId);
            }
            else
            {
                await DownloadPackageAsync(boxId, release.Id);
            }
        });

        exception.Code.ShouldBe(DevicesErrorCodes.BranchBoxRevoked);
    }

    /// <summary>
    /// İzin token üretimiyle aynıdır ve cevap denetim kaydına girmez (token taşır). Test host'u
    /// izinleri her zaman verdiği için sözleşme özniteliklerden okunur.
    /// </summary>
    [Theory]
    [InlineData(nameof(HostBranchBoxAppService.GetInstallFileAsync))]
    [InlineData(nameof(HostBranchBoxAppService.GetInstallableReleasesAsync))]
    [InlineData(nameof(HostBranchBoxAppService.GetInstallPackageAsync))]
    public void Should_Require_Credential_Permission_And_Disable_Auditing(string methodName)
    {
        var method = typeof(HostBranchBoxAppService).GetMethod(methodName)!;

        method.GetCustomAttributes<AuthorizeAttribute>().Select(x => x.Policy)
            .ShouldBe(new[] { DevicesPermissions.HostBranchBoxes.ManageCredentials });
        method.IsDefined(typeof(DisableAuditingAttribute), inherit: true).ShouldBeTrue();
    }

    /// <summary>
    /// Doğrulanmış birincil özel alan adı varsa bulut adresi odur; yoksa (ya da alan adı henüz
    /// doğrulanmamışsa) kiracının platform alt alan adıdır.
    /// </summary>
    [Theory]
    [InlineData(true, true, "https://siparis.yildizrestoran.com:44361/")]
    [InlineData(false, false, "https://yildiz.restaurant-web.test:44361/")]
    [InlineData(true, false, "https://yildiz.restaurant-web.test:44361/")]
    public async Task Should_Use_Verified_Custom_Domain_Else_Platform_Subdomain(
        bool hasPrimaryDomain,
        bool isVerified,
        string expectedCloudBaseUrl)
    {
        var boxId = await CreateBoxAsync();

        if (hasPrimaryDomain)
        {
            await WithUnitOfWorkAsync(async () =>
            {
                var domain = new TenantDomain(Guid.NewGuid(), _tenantId, "siparis.yildizrestoran.com", "dogrulama");
                domain.SetPrimary(true);
                domain.RecordVerificationAttempt(isVerified, DateTime.UtcNow);
                await GetRequiredService<IRepository<TenantDomain, Guid>>().InsertAsync(domain, autoSave: true);
            });
        }

        var file = await DownloadAsync(boxId);

        file.CloudBaseUrl.ShouldBe(expectedCloudBaseUrl);
    }

    /// <summary>
    /// Dosya enrollment token'ı dışında sır taşımaz: imza özel anahtarı, kutunun kalıcı sırrı ve
    /// SQL parolası yoktur. Alan listesi sabittir; yeni alan bu testi bilinçli olarak değiştirir.
    /// </summary>
    [Fact]
    public void Should_Carry_No_Secret_Other_Than_Enrollment_Token()
    {
        typeof(BranchBoxInstallFileDto).GetProperties().Select(x => x.Name).OrderBy(x => x).ShouldBe(new[]
        {
            nameof(BranchBoxInstallFileDto.BoxId),
            nameof(BranchBoxInstallFileDto.BoxName),
            nameof(BranchBoxInstallFileDto.CloudBaseUrl),
            nameof(BranchBoxInstallFileDto.EnrollmentToken),
            nameof(BranchBoxInstallFileDto.EnrollmentTokenExpiresAt),
            nameof(BranchBoxInstallFileDto.FormatVersion),
            nameof(BranchBoxInstallFileDto.IssuedAt),
            nameof(BranchBoxInstallFileDto.OrganizationUnitId),
            nameof(BranchBoxInstallFileDto.TenantId)
        }.OrderBy(x => x));
    }

    /* ========================================
     * KURULUM
     * ======================================== */

    private Task<Guid> CreateBoxAsync() =>
        InTenantAsync(async () => (await _boxManager.CreateAsync(_branchId, "Kutu")).Id);

    private Task<BranchBoxInstallFileDto> DownloadAsync(Guid boxId) =>
        WithResultAsync(() => _hostAppService.GetInstallFileAsync(boxId));

    private Task<BranchBoxReleaseDto> UploadAsync(byte[] package) =>
        WithResultAsync(() => _releaseAppService.UploadAsync(new UploadBranchBoxReleaseDto
        {
            Package = new RemoteStreamContent(new MemoryStream(package), "branchbox.zip", "application/zip")
        }));

    private async Task<(Dictionary<string, byte[]> Entries, BranchBoxInstallFileDto InstallFile, string FileName)> DownloadPackageAsync(
        Guid boxId, Guid releaseId)
    {
        var content = await WithResultAsync(() =>
            _hostAppService.GetInstallPackageAsync(boxId, new GetBranchBoxInstallPackageDto { ReleaseId = releaseId }));

        using var stream = content.GetStream();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        var entries = ReadEntries(buffer.ToArray());

        // Kurulum betiği dosyayı bu biçimde okur: arayüzün bugün yazdığı camelCase JSON.
        var installFile = JsonSerializer.Deserialize<BranchBoxInstallFileDto>(
            entries[BranchBoxInstallFileConsts.FileName], new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        return (entries, installFile, content.FileName!);
    }

    private static Dictionary<string, byte[]> ReadEntries(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        return archive.Entries.Where(x => x.Name.Length > 0).ToDictionary(x => x.FullName, x =>
        {
            using var entry = x.Open();
            using var buffer = new MemoryStream();
            entry.CopyTo(buffer);
            return buffer.ToArray();
        });
    }

    private async Task<T> InTenantAsync<T>(Func<Task<T>> action)
    {
        using (_currentTenant.Change(_tenantId))
        {
            return await WithResultAsync(action);
        }
    }

    private async Task<T> WithResultAsync<T>(Func<Task<T>> action)
    {
        T result = default!;
        await WithUnitOfWorkAsync(async () => result = await action());

        return result;
    }
}
