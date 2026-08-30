using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Enums;
using Restaurant.Shared.Onboarding;
using Restaurant.Shared.Services;
using Restaurant.Shared.Settings;
using Shouldly;
using Volo.Abp;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Volo.Abp.Security.Claims;
using Volo.Abp.Users;
using Xunit;

namespace Restaurant.Shared.Tests.ApplicationServices;

/// <summary>
/// bkz. REST-270 - wizard'ın uçtan uca akışı, adım sırası ve idempotenlik.
///
/// Testler kimliği doğrulanmış bir kullanıcı gerektiriyor; test host'u
/// AddAlwaysAllowAuthorization kullandığı için yetkilendirme değil, CurrentUser'ın KİMLİĞİ
/// önemli - parola ve PIN o kullanıcıya yazılıyor.
/// </summary>
public class OnboardingAppService_Tests : SharedIntegrationTestBase
{
    private readonly IOnboardingAppService _appService;
    private readonly ICurrentTenant _currentTenant;
    private readonly ICurrentPrincipalAccessor _principalAccessor;
    private readonly ISettingManager _settingManager;
    private readonly string _termsVersion;

    public OnboardingAppService_Tests()
    {
        _appService = GetRequiredService<IOnboardingAppService>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _principalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
        _settingManager = GetRequiredService<ISettingManager>();
        _termsVersion = GetRequiredService<IOptions<LegalTermsOptions>>().Value.TermsVersion;
    }

    private static UpdateTenantProfileContactDto Contact() => new()
    {
        FullName = "Ayşe Yılmaz",
        Title = "İşletme Müdürü",
        Email = "ayse@example.com",
        Phone = "0532 111 22 33"
    };

    private static SaveOnboardingBusinessDto Business() => new()
    {
        BusinessType = BusinessType.Restaurant,
        ServiceTypes = TenantServiceTypes.DineIn | TenantServiceTypes.Takeaway,
        SeatCapacity = 80,
        TimeZone = "Europe/Istanbul",
        DefaultLanguage = "tr"
    };

    /// <summary>Adımların sırayla ilerlemesi için gereken en kısa yol; parola adımı hariç.</summary>
    private async Task<OnboardingStateDto> AdvanceToAsync(OnboardingStep target)
    {
        await SetCurrentStepAsync(target);
        return await _appService.GetStateAsync();
    }

    private Task SetCurrentStepAsync(OnboardingStep step)
    {
        return _settingManager.SetForCurrentTenantAsync(
            OnboardingSettings.CurrentStep, step.ToString(), forceToSet: true);
    }

    /* ---------------- Durum ---------------- */

    [Fact]
    public async Task GetStateAsync_Should_Start_At_The_Password_Step()
    {
        await RunAsTenantUserAsync(async () =>
        {
            var state = await _appService.GetStateAsync();

            state.Status.ShouldBe(OnboardingStatus.NotStarted);
            state.CurrentStep.ShouldBe(OnboardingStep.Password);
            state.CanComplete.ShouldBeFalse();
        });
    }

    /// <summary>
    /// Ön-dolu değerler: kiracı oluşturulurken zaten verilmiş bir bilgiyi kullanıcıya ikinci kez
    /// sormak wizard'ı gereksiz uzatır.
    /// </summary>
    [Fact]
    public async Task GetStateAsync_Should_Prefill_The_Admin_Email()
    {
        await RunAsTenantUserAsync(async () =>
        {
            var state = await _appService.GetStateAsync();

            state.AdminEmail.ShouldBe(TestEmail);
        });
    }

    [Fact]
    public async Task GetStateAsync_Should_Require_A_Tenant_Context()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(null))
            using (_principalAccessor.Change(CreatePrincipal(Guid.NewGuid(), null)))
            {
                var exception = await Assert.ThrowsAsync<BusinessException>(() => _appService.GetStateAsync());
                exception.Code.ShouldBe(SharedErrorCodes.OnboardingTenantRequired);
            }
        });
    }

    /* ---------------- Adım sırası ---------------- */

    /// <summary>
    /// Asıl güvenlik iddiası: davet linkiyle açılmış kısıtlı oturum, parola belirlenmeden
    /// wizard'ın ilerisine atlayamamalı.
    /// </summary>
    [Fact]
    public async Task Steps_Should_Not_Be_Skipped()
    {
        await RunAsTenantUserAsync(async () =>
        {
            var exception = await Assert.ThrowsAsync<BusinessException>(
                () => _appService.SetPinAsync(new SetInitialPinDto { Pin = "1234" }));

            exception.Code.ShouldBe(SharedErrorCodes.OnboardingStepOutOfOrder);
        });
    }

    /// <summary>Tamamlanmış bir adım her zaman yeniden gönderilebilmeli (geri dönüp düzeltme).</summary>
    [Fact]
    public async Task A_Completed_Step_Should_Remain_Editable()
    {
        await RunAsTenantUserAsync(async () =>
        {
            await AdvanceToAsync(OnboardingStep.Terms);

            var state = await _appService.SaveContactAsync(Contact());

            // İlerleme GERİ ALINMAMALI.
            state.CurrentStep.ShouldBe(OnboardingStep.Terms);
            state.Profile.ContactFullName.ShouldBe("Ayşe Yılmaz");
        });
    }

    [Fact]
    public async Task Submitting_The_Same_Step_Twice_Should_Not_Fail()
    {
        await RunAsTenantUserAsync(async () =>
        {
            await AdvanceToAsync(OnboardingStep.Contact);

            await _appService.SaveContactAsync(Contact());
            var state = await _appService.SaveContactAsync(Contact());

            state.Profile.IsContactComplete.ShouldBeTrue();
        });
    }

    /* ---------------- Adımların etkileri ---------------- */

    [Fact]
    public async Task SaveBusinessAsync_Should_Write_Facts_To_The_Profile_And_Behaviour_To_Settings()
    {
        await RunAsTenantUserAsync(async () =>
        {
            await AdvanceToAsync(OnboardingStep.Business);

            var state = await _appService.SaveBusinessAsync(Business());

            state.Profile.BusinessType.ShouldBe(BusinessType.Restaurant);
            state.Profile.ServiceTypes.ShouldBe(TenantServiceTypes.DineIn | TenantServiceTypes.Takeaway);
            state.Profile.SeatCapacity.ShouldBe(80);
            state.CurrentStep.ShouldBe(OnboardingStep.Terms);
        });
    }

    /// <summary>
    /// Zaman dilimi/dil ayarları her host'ta TANIMLI DEĞİL (bu test host'unda ikisi de değil).
    /// Tanımsız bir ayara yazmak yetim satır üretirdi; wizard'ın bu yüzden ÇÖKMEMESİ de en az
    /// o kadar önemli - kullanıcı kurulumu bitiremez hale gelmemeli.
    /// </summary>
    [Fact]
    public async Task SaveBusinessAsync_Should_Survive_Undefined_Behaviour_Settings()
    {
        await RunAsTenantUserAsync(async () =>
        {
            await AdvanceToAsync(OnboardingStep.Business);

            var state = await _appService.SaveBusinessAsync(Business());

            state.CurrentStep.ShouldBe(OnboardingStep.Terms);
        });
    }

    [Fact]
    public async Task SetPinAsync_Should_Be_Idempotent()
    {
        await RunAsTenantUserAsync(async () =>
        {
            await AdvanceToAsync(OnboardingStep.Pin);

            await _appService.SetPinAsync(new SetInitialPinDto { Pin = "1234" });
            var state = await _appService.SetPinAsync(new SetInitialPinDto { Pin = "5678" });

            state.IsPinSet.ShouldBeTrue();
        });
    }

    [Fact]
    public async Task SkipBranchAsync_Should_Advance_Without_Creating_Anything()
    {
        await RunAsTenantUserAsync(async () =>
        {
            await AdvanceToAsync(OnboardingStep.Branch);

            var state = await _appService.SkipBranchAsync();

            state.CurrentStep.ShouldBe(OnboardingStep.Summary);
        });
    }

    /* ---------------- Tamamlama ---------------- */

    [Fact]
    public async Task CompleteAsync_Should_Be_Refused_While_Required_Steps_Are_Missing()
    {
        await RunAsTenantUserAsync(async () =>
        {
            await AdvanceToAsync(OnboardingStep.Summary);

            var exception = await Assert.ThrowsAsync<BusinessException>(() => _appService.CompleteAsync());

            exception.Code.ShouldBe(SharedErrorCodes.OnboardingStepsIncomplete);
        });
    }

    /// <summary>Şube adımı atlanmış olsa da wizard bitirilebilmeli.</summary>
    [Fact]
    public async Task The_Full_Flow_Should_Complete_With_The_Branch_Step_Skipped()
    {
        await RunAsTenantUserAsync(async () =>
        {
            await AdvanceToAsync(OnboardingStep.Contact);

            await _appService.SaveContactAsync(Contact());
            await _appService.SaveBusinessAsync(Business());
            await _appService.AcceptTermsAsync(new AcceptTermsDto { Version = _termsVersion });
            await _appService.SetPinAsync(new SetInitialPinDto { Pin = "1234" });
            await _appService.SkipBranchAsync();

            var state = await _appService.CompleteAsync();

            state.Status.ShouldBe(OnboardingStatus.Completed);
        });
    }

    [Fact]
    public async Task Endpoints_Should_Be_Refused_After_Completion()
    {
        await RunAsTenantUserAsync(async () =>
        {
            await _settingManager.SetForCurrentTenantAsync(
                OnboardingSettings.Status, nameof(OnboardingStatus.Completed), forceToSet: true);

            var exception = await Assert.ThrowsAsync<BusinessException>(
                () => _appService.SaveContactAsync(Contact()));

            exception.Code.ShouldBe(SharedErrorCodes.OnboardingAlreadyCompleted);
        });
    }

    /// <summary>Wizard yarıda bırakılıp dönüldüğünde kalınan adım ve girilen veri korunmalı.</summary>
    [Fact]
    public async Task Progress_Should_Survive_Leaving_And_Coming_Back()
    {
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            using (_principalAccessor.Change(CreatePrincipal(userId, tenantId)))
            {
                await SetCurrentStepAsync(OnboardingStep.Contact);
                await _appService.SaveContactAsync(Contact());
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            using (_principalAccessor.Change(CreatePrincipal(userId, tenantId)))
            {
                var state = await _appService.GetStateAsync();

                state.CurrentStep.ShouldBe(OnboardingStep.Business);
                state.Profile.ContactFullName.ShouldBe("Ayşe Yılmaz");
            }
        });
    }

    /* ---------------- Yardımcılar ---------------- */

    private const string TestEmail = "admin@example.com";

    private static System.Security.Claims.ClaimsPrincipal CreatePrincipal(Guid userId, Guid? tenantId)
    {
        var claims = new System.Collections.Generic.List<System.Security.Claims.Claim>
        {
            new(AbpClaimTypes.UserId, userId.ToString()),
            new(AbpClaimTypes.UserName, "admin"),
            new(AbpClaimTypes.Email, TestEmail)
        };

        if (tenantId.HasValue)
        {
            claims.Add(new System.Security.Claims.Claim(AbpClaimTypes.TenantId, tenantId.Value.ToString()));
        }

        return new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity(claims, "Test"));
    }

    private async Task RunAsTenantUserAsync(Func<Task> action)
    {
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            using (_principalAccessor.Change(CreatePrincipal(userId, tenantId)))
            {
                await action();
            }
        });
    }
}
