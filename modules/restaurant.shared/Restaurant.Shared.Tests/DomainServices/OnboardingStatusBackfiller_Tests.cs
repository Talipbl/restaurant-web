using System;
using System.Threading.Tasks;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Onboarding;
using Restaurant.Shared.Settings;
using Shouldly;
using Volo.Abp.SettingManagement;
using Xunit;

namespace Restaurant.Shared.Tests.DomainServices;

/// <summary>
/// bkz. REST-275 - bu özellikten önce oluşmuş kiracıların wizard'a kilitlenmemesi.
///
/// Buradaki hataların ikisi de sessiz ve ağır: muafiyet yazılmazsa çalışan kiracılar giriş
/// yapamaz hale gelir; fazla yazılırsa yeni kiracılar wizard'ı hiç görmez ve özellik tamamen
/// devre dışı kalır.
/// </summary>
public class OnboardingStatusBackfiller_Tests : SharedIntegrationTestBase
{
    private readonly OnboardingStatusBackfiller _backfiller;
    private readonly OnboardingTokenManager _tokenManager;
    private readonly ISettingManager _settingManager;

    public OnboardingStatusBackfiller_Tests()
    {
        _backfiller = GetRequiredService<OnboardingStatusBackfiller>();
        _tokenManager = GetRequiredService<OnboardingTokenManager>();
        _settingManager = GetRequiredService<ISettingManager>();
    }

    private Task<string?> GetStatusAsync(Guid tenantId)
    {
        return _settingManager.GetOrNullForTenantAsync(
            OnboardingSettings.Status, tenantId, fallback: false);
    }

    /// <summary>Özellikten önce oluşmuş kiracı: durumu hiç yazılmamıştır.</summary>
    [Fact]
    public async Task A_Tenant_That_Predates_The_Feature_Should_Be_Exempted()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            (await _backfiller.BackfillAsync(tenantId)).ShouldBeTrue();

            (await GetStatusAsync(tenantId)).ShouldBe(nameof(OnboardingStatus.Completed));
        });
    }

    [Fact]
    public async Task Running_It_Twice_Should_Have_No_Further_Effect()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            (await _backfiller.BackfillAsync(tenantId)).ShouldBeTrue();
            (await _backfiller.BackfillAsync(tenantId)).ShouldBeFalse();

            (await GetStatusAsync(tenantId)).ShouldBe(nameof(OnboardingStatus.Completed));
        });
    }

    /// <summary>
    /// Devam eden bir kurulum EZİLMEMELİ: kullanıcı wizard'ın ortasındayken migrator çalışırsa
    /// kurulum yarım kalmış halde "tamamlandı" sayılırdı.
    /// </summary>
    [Fact]
    public async Task An_Onboarding_In_Progress_Should_Not_Be_Overwritten()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _settingManager.SetForTenantAsync(
                tenantId, OnboardingSettings.Status, nameof(OnboardingStatus.InProgress));

            (await _backfiller.BackfillAsync(tenantId)).ShouldBeFalse();

            (await GetStatusAsync(tenantId)).ShouldBe(nameof(OnboardingStatus.InProgress));
        });
    }

    /// <summary>
    /// EN KRİTİK DAVRANIŞ: davet üretilmiş yeni bir kiracı, migrator yeniden çalışsa bile muaf
    /// tutulmamalı - aksi halde wizard'ı hiç görmez ve özellik sessizce devre dışı kalır.
    /// Bu, IssueForInviteAsync'in NotStarted işaretlemesine bağlı; iki parça birlikte anlamlı.
    /// </summary>
    [Fact]
    public async Task A_Newly_Invited_Tenant_Should_Never_Be_Exempted()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _tokenManager.IssueForInviteAsync(tenantId);

            (await GetStatusAsync(tenantId)).ShouldBe(nameof(OnboardingStatus.NotStarted));

            (await _backfiller.BackfillAsync(tenantId)).ShouldBeFalse();

            (await GetStatusAsync(tenantId)).ShouldBe(nameof(OnboardingStatus.NotStarted));
        });
    }

    /// <summary>Yeniden davet, ilerlemeyi geri almamalı (NotStarted'a döndürmemeli).</summary>
    [Fact]
    public async Task Reissuing_An_Invite_Should_Not_Reset_The_Progress()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _settingManager.SetForTenantAsync(
                tenantId, OnboardingSettings.Status, nameof(OnboardingStatus.InProgress));

            await _tokenManager.IssueForInviteAsync(tenantId);

            (await GetStatusAsync(tenantId)).ShouldBe(nameof(OnboardingStatus.InProgress));
        });
    }

    [Fact]
    public async Task An_Already_Completed_Tenant_Should_Stay_Completed()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            await _settingManager.SetForTenantAsync(
                tenantId, OnboardingSettings.Status, nameof(OnboardingStatus.Completed));

            (await _backfiller.BackfillAsync(tenantId)).ShouldBeFalse();

            (await GetStatusAsync(tenantId)).ShouldBe(nameof(OnboardingStatus.Completed));
        });
    }
}
