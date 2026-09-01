using System;
using System.Threading.Tasks;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Onboarding;
using Restaurant.Shared.Settings;
using Shouldly;
using Volo.Abp;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>
/// bkz. REST-268 - davet üretme politikası ve link kurulumu.
///
/// E-posta gönderimi ve kiracı oluşturma kancası Restaurant.Web'de yaşıyor ve o projenin test
/// altyapısı yok; burada davranışın test edilebilir çekirdeği doğrulanıyor.
/// </summary>
public class OnboardingInvite_Tests : SharedIntegrationTestBase
{
    private readonly OnboardingTokenManager _manager;
    private readonly ISettingManager _settingManager;
    private readonly ICurrentTenant _currentTenant;

    public OnboardingInvite_Tests()
    {
        _manager = GetRequiredService<OnboardingTokenManager>();
        _settingManager = GetRequiredService<ISettingManager>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    [Fact]
    public async Task IssueForInviteAsync_Should_Return_A_Usable_Token_And_An_Expiry()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var invite = await _manager.IssueForInviteAsync(tenantId);

            invite.RawToken.ShouldNotBeNullOrWhiteSpace();
            invite.ExpiresAt.ShouldBeGreaterThan(DateTime.Now);

            using (_currentTenant.Change(tenantId))
            {
                (await _manager.ValidateAsync(invite.RawToken))
                    .ShouldBe(OnboardingInviteValidationResult.Valid);
            }
        });
    }

    /// <summary>
    /// "Yeniden gönder" / "linki kopyala" her seferinde YENİ token üretir; öncekinin çalışmaya
    /// devam etmesi, iptal edilmiş bir linkin hâlâ geçerli olması demek olurdu.
    /// </summary>
    [Fact]
    public async Task Issuing_A_New_Invite_Should_Invalidate_The_Previous_Link()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var first = await _manager.IssueForInviteAsync(tenantId);
            var second = await _manager.IssueForInviteAsync(tenantId);

            second.RawToken.ShouldNotBe(first.RawToken);

            using (_currentTenant.Change(tenantId))
            {
                (await _manager.ValidateAsync(first.RawToken))
                    .ShouldBe(OnboardingInviteValidationResult.Mismatch);

                (await _manager.ValidateAsync(second.RawToken))
                    .ShouldBe(OnboardingInviteValidationResult.Valid);
            }
        });
    }

    /// <summary>
    /// Asıl güvenlik iddiası: kurulumu bitmiş bir hesaba yeni giriş linki üretilememeli, aksi
    /// halde tek kullanımlık davet kalıcı bir arka kapıya dönüşürdü.
    /// </summary>
    [Fact]
    public async Task IssueForInviteAsync_Should_Refuse_A_Tenant_That_Completed_Onboarding()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _settingManager.SetForTenantAsync(
                tenantId, OnboardingSettings.Status, nameof(OnboardingStatus.Completed));

            var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
            {
                await _manager.IssueForInviteAsync(tenantId);
            });

            exception.Code.ShouldBe(SharedErrorCodes.OnboardingAlreadyCompleted);
        });
    }

    /// <summary>Yarım kalmış bir onboarding'de yeniden davet gönderilebilmeli.</summary>
    [Fact]
    public async Task IssueForInviteAsync_Should_Allow_A_Tenant_That_Is_Still_In_Progress()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.IssueForInviteAsync(tenantId);

            using (_currentTenant.Change(tenantId))
            {
                await _manager.ConsumeAsync();
            }

            var invite = await _manager.IssueForInviteAsync(tenantId);

            using (_currentTenant.Change(tenantId))
            {
                (await _manager.ValidateAsync(invite.RawToken))
                    .ShouldBe(OnboardingInviteValidationResult.Valid);
            }
        });
    }

    /* ---------------- Link kurulumu ---------------- */

    [Fact]
    public void Build_Should_Put_The_Token_In_The_Path_Not_The_Query_String()
    {
        var link = OnboardingInviteLinkBuilder.Build("yildiz-restoran.restaurant-web.com", "abc123");

        link.ShouldBe("https://yildiz-restoran.restaurant-web.com/onboarding/abc123");
        link.ShouldNotContain("?");
    }

    /// <summary>
    /// Kiracı linkin HOSTNAME'inden çözülür; linke __tenant eklenmesi REST-245'teki kiracı
    /// sızıntısını geri getirirdi.
    /// </summary>
    [Fact]
    public void Build_Should_Never_Add_A_Tenant_Query_Parameter()
    {
        OnboardingInviteLinkBuilder
            .Build("yildiz-restoran.localhost", "abc123")
            .ShouldNotContain("__tenant");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ResolveHostname_Should_Fall_Back_To_The_Slug_Subdomain(string? primaryHostname)
    {
        OnboardingInviteLinkBuilder
            .ResolveHostname(primaryHostname, "yildiz-restoran", "restaurant-web.com")
            .ShouldBe("yildiz-restoran.restaurant-web.com");
    }

    [Fact]
    public void ResolveHostname_Should_Prefer_A_Verified_Custom_Domain()
    {
        OnboardingInviteLinkBuilder
            .ResolveHostname("siparis.yildizrestoran.com", "yildiz-restoran", "restaurant-web.com")
            .ShouldBe("siparis.yildizrestoran.com");
    }

    [Fact]
    public void ResolveHostname_Should_Tolerate_A_Root_Domain_With_Stray_Separators()
    {
        OnboardingInviteLinkBuilder
            .ResolveHostname(null, "yildiz-restoran", ".restaurant-web.com/")
            .ShouldBe("yildiz-restoran.restaurant-web.com");
    }

    [Theory]
    [InlineData("", "token")]
    [InlineData("host", "")]
    public void Build_Should_Refuse_Incomplete_Input(string hostname, string token)
    {
        Assert.Throws<ArgumentException>(() => OnboardingInviteLinkBuilder.Build(hostname, token));
    }
}
