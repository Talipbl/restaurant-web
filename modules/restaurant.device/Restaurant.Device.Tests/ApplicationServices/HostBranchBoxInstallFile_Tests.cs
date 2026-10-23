using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using Restaurant.Devices.Dtos;
using Restaurant.Devices.Enums;
using Restaurant.Devices.Permissions;
using Restaurant.Devices.Services;
using Restaurant.Shared.MultiTenancy;
using Shouldly;
using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Auditing;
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
    private readonly BranchBoxManager _boxManager;
    private readonly ICurrentTenant _currentTenant;

    public HostBranchBoxInstallFile_Tests()
    {
        _hostAppService = GetRequiredService<IHostBranchBoxAppService>();
        _boxManager = GetRequiredService<BranchBoxManager>();
        _currentTenant = GetRequiredService<ICurrentTenant>();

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

    /// <summary>Kimliği olan kutu mevcut kimliğiyle yeniden kurulur; dosya token taşımaz.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Should_Not_Carry_Token_For_Enrolled_Box(bool active)
    {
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

        var file = await DownloadAsync(boxId);

        file.BoxId.ShouldBe(boxId);
        file.EnrollmentToken.ShouldBeNull();
        file.EnrollmentTokenExpiresAt.ShouldBeNull();
    }

    [Fact]
    public async Task Should_Reject_Download_For_Revoked_Box()
    {
        var boxId = await CreateBoxAsync();
        await InTenantAsync(() => _boxManager.RevokeAsync(boxId, "kutu iade edildi"));

        var exception = await Should.ThrowAsync<BusinessException>(() => DownloadAsync(boxId));

        exception.Code.ShouldBe(DevicesErrorCodes.BranchBoxRevoked);
    }

    /// <summary>
    /// İzin token üretimiyle aynıdır ve cevap denetim kaydına girmez (token taşır). Test host'u
    /// izinleri her zaman verdiği için sözleşme özniteliklerden okunur.
    /// </summary>
    [Fact]
    public void Should_Require_Credential_Permission_And_Disable_Auditing()
    {
        var method = typeof(HostBranchBoxAppService).GetMethod(nameof(HostBranchBoxAppService.GetInstallFileAsync))!;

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
