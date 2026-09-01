using System;
using System.Threading.Tasks;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Onboarding;
using Restaurant.Shared.Settings;
using Shouldly;
using Volo.Abp;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>bkz. REST-267 - davet token'ının üretilmesi, doğrulanması, tüketilmesi ve iptali.</summary>
public class OnboardingTokenManager_Tests : SharedIntegrationTestBase
{
    private readonly OnboardingTokenManager _manager;
    private readonly ISettingManager _settingManager;
    private readonly ICurrentTenant _currentTenant;
    private readonly ISettingDefinitionManager _settingDefinitionManager;

    public OnboardingTokenManager_Tests()
    {
        _manager = GetRequiredService<OnboardingTokenManager>();
        _settingManager = GetRequiredService<ISettingManager>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _settingDefinitionManager = GetRequiredService<ISettingDefinitionManager>();
    }

    /// <summary>
    /// Güvenlik sınırının bekçisi: token ayarlarından herhangi biri istemciye açılırsa hash
    /// /api/abp/application-configuration yanıtıyla herkese sızar. Bu test o bayrağın yanlışlıkla
    /// değiştirilmesini yakalar.
    /// </summary>
    [Theory]
    [InlineData(OnboardingSettings.InviteTokenHash)]
    [InlineData(OnboardingSettings.InviteExpiresAt)]
    [InlineData(OnboardingSettings.InviteConsumedAt)]
    public async Task Invite_Settings_Should_Never_Be_Visible_To_Clients(string settingName)
    {
        var definition = await _settingDefinitionManager.GetAsync(settingName);
        definition.IsVisibleToClients.ShouldBeFalse();
    }

    [Theory]
    [InlineData(OnboardingSettings.Status)]
    [InlineData(OnboardingSettings.CurrentStep)]
    public async Task Flow_State_Settings_Should_Be_Visible_To_Clients(string settingName)
    {
        var definition = await _settingDefinitionManager.GetAsync(settingName);
        definition.IsVisibleToClients.ShouldBeTrue();
    }

    [Fact]
    public async Task IssueAsync_Should_Not_Persist_The_Raw_Token()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var rawToken = await _manager.IssueAsync(tenantId);

            rawToken.ShouldNotBeNullOrWhiteSpace();

            var storedHash = await _settingManager.GetOrNullForTenantAsync(
                OnboardingSettings.InviteTokenHash, tenantId, fallback: false);

            storedHash.ShouldNotBeNullOrWhiteSpace();
            storedHash.ShouldNotBe(rawToken);
        });
    }

    [Fact]
    public async Task IssueAsync_Should_Produce_A_Different_Token_Every_Time()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var first = await _manager.IssueAsync(tenantId);
            var second = await _manager.IssueAsync(tenantId);

            second.ShouldNotBe(first);
        });
    }

    [Fact]
    public async Task ValidateAsync_Should_Accept_A_Freshly_Issued_Token()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var rawToken = await _manager.IssueAsync(tenantId);

            using (_currentTenant.Change(tenantId))
            {
                var result = await _manager.ValidateAsync(rawToken);
                result.ShouldBe(OnboardingInviteValidationResult.Valid);
            }
        });
    }

    [Fact]
    public async Task ValidateAsync_Should_Reject_A_Token_That_Was_Never_Issued()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                var result = await _manager.ValidateAsync("there-is-no-such-token");
                result.ShouldBe(OnboardingInviteValidationResult.NotIssued);
            }
        });
    }

    [Fact]
    public async Task ValidateAsync_Should_Reject_A_Wrong_Token()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.IssueAsync(tenantId);

            using (_currentTenant.Change(tenantId))
            {
                var result = await _manager.ValidateAsync("definitely-not-the-issued-token");
                result.ShouldBe(OnboardingInviteValidationResult.Mismatch);
            }
        });
    }

    /// <summary>
    /// Asıl güvenlik iddiası: token kiracıya BAĞLIDIR. Aynı ham token, başka bir kiracının
    /// adresinden gelirse kabul edilmemelidir.
    /// </summary>
    [Fact]
    public async Task ValidateAsync_Should_Not_Accept_Another_Tenants_Token()
    {
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var rawToken = await _manager.IssueAsync(tenantId);
            await _manager.IssueAsync(otherTenantId);

            using (_currentTenant.Change(otherTenantId))
            {
                var result = await _manager.ValidateAsync(rawToken);
                result.ShouldBe(OnboardingInviteValidationResult.Mismatch);
            }
        });
    }

    [Fact]
    public async Task ValidateAsync_Should_Reject_An_Expired_Token()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var rawToken = await _manager.IssueAsync(tenantId, TimeSpan.FromSeconds(-1));

            using (_currentTenant.Change(tenantId))
            {
                var result = await _manager.ValidateAsync(rawToken);
                result.ShouldBe(OnboardingInviteValidationResult.Expired);
            }
        });
    }

    [Fact]
    public async Task ValidateAsync_Should_Require_A_Tenant_Context()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(null))
            {
                var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                {
                    await _manager.ValidateAsync("any-token");
                });

                exception.Code.ShouldBe(SharedErrorCodes.OnboardingTenantRequired);
            }
        });
    }

    [Fact]
    public async Task ConsumeAsync_Should_Start_The_Flow_And_Burn_The_Token()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var rawToken = await _manager.IssueAsync(tenantId);

            using (_currentTenant.Change(tenantId))
            {
                await _manager.ConsumeAsync();

                var result = await _manager.ValidateAsync(rawToken);
                result.ShouldBe(OnboardingInviteValidationResult.AlreadyConsumed);
            }

            var status = await _settingManager.GetOrNullForTenantAsync(
                OnboardingSettings.Status, tenantId, fallback: false);

            status.ShouldBe(nameof(OnboardingStatus.InProgress));
        });
    }

    /// <summary>
    /// Yeniden davet gönderimi (REST-268) yarım kalmış ilerlemeyi silmemeli: yalnızca token
    /// yenilenir, akışın durumu olduğu gibi kalır.
    /// </summary>
    [Fact]
    public async Task IssueAsync_Should_Revive_A_Consumed_Invite_Without_Resetting_Progress()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _manager.IssueAsync(tenantId);

            using (_currentTenant.Change(tenantId))
            {
                await _manager.ConsumeAsync();
            }

            var newToken = await _manager.IssueAsync(tenantId);

            using (_currentTenant.Change(tenantId))
            {
                var result = await _manager.ValidateAsync(newToken);
                result.ShouldBe(OnboardingInviteValidationResult.Valid);
            }

            var status = await _settingManager.GetOrNullForTenantAsync(
                OnboardingSettings.Status, tenantId, fallback: false);

            status.ShouldBe(nameof(OnboardingStatus.InProgress));
        });
    }

    [Fact]
    public async Task RevokeAsync_Should_Invalidate_The_Pending_Invite()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            var rawToken = await _manager.IssueAsync(tenantId);

            await _manager.RevokeAsync(tenantId);

            using (_currentTenant.Change(tenantId))
            {
                var result = await _manager.ValidateAsync(rawToken);
                result.ShouldBe(OnboardingInviteValidationResult.NotIssued);
            }
        });
    }
}
