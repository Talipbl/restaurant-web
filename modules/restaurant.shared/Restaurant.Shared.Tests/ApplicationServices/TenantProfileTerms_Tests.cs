using System;
using System.Net;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Restaurant.Shared.Dtos;
using Restaurant.Shared.Onboarding;
using Restaurant.Shared.Services;
using Shouldly;
using Volo.Abp;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Restaurant.Shared.Tests.ApplicationServices;

/// <summary>bkz. REST-273 - versiyonlu sözleşme / KVKK onayı.</summary>
public class TenantProfileTerms_Tests : SharedIntegrationTestBase
{
    private readonly ITenantProfileAppService _appService;
    private readonly ICurrentTenant _currentTenant;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly string _currentVersion;

    public TenantProfileTerms_Tests()
    {
        _appService = GetRequiredService<ITenantProfileAppService>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
        _httpContextAccessor = GetRequiredService<IHttpContextAccessor>();
        _currentVersion = GetRequiredService<IOptions<LegalTermsOptions>>().Value.TermsVersion;
    }

    [Fact]
    public async Task GetTermsAsync_Should_Expose_The_Current_Version_And_Text_Locations()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(Guid.NewGuid()))
            {
                var terms = await _appService.GetTermsAsync();

                terms.Version.ShouldBe(_currentVersion);
                terms.TermsUrl.ShouldContain(_currentVersion);
                terms.PrivacyUrl.ShouldContain(_currentVersion);
                terms.Culture.ShouldBeOneOf("tr", "en", "ru");
                terms.IsAccepted.ShouldBeFalse();
            }
        });
    }

    [Fact]
    public async Task AcceptTermsAsync_Should_Record_Version_Time_And_User()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                var profile = await _appService.AcceptTermsAsync(new AcceptTermsDto
                {
                    Version = _currentVersion,
                    MarketingConsent = true
                });

                profile.TermsVersion.ShouldBe(_currentVersion);
                profile.TermsAcceptedAt.ShouldNotBeNull();
                profile.MarketingConsent.ShouldBeTrue();
            }
        });

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                var terms = await _appService.GetTermsAsync();
                terms.IsAccepted.ShouldBeTrue();
            }
        });
    }

    /// <summary>
    /// Asıl hukuki iddia: kullanıcı GÖRMEDİĞİ bir metni onaylamış sayılamaz. Eski bir sayfa
    /// açık bırakılmışsa gönderilen sürüm eski kalır ve istek reddedilmelidir.
    /// </summary>
    [Fact]
    public async Task AcceptTermsAsync_Should_Reject_A_Stale_Version()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(Guid.NewGuid()))
            {
                var exception = await Assert.ThrowsAsync<BusinessException>(async () =>
                {
                    await _appService.AcceptTermsAsync(new AcceptTermsDto { Version = "1900-01-01" });
                });

                exception.Code.ShouldBe(SharedErrorCodes.TenantProfileTermsVersionMismatch);
            }
        });
    }

    [Fact]
    public async Task AcceptTermsAsync_Should_Reject_An_Empty_Version()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(Guid.NewGuid()))
            {
                await Assert.ThrowsAsync<BusinessException>(async () =>
                {
                    await _appService.AcceptTermsAsync(new AcceptTermsDto { Version = "" });
                });
            }
        });
    }

    /// <summary>Pazarlama izni zorunlu değildir: verilmeden de onay tamamlanabilmeli.</summary>
    [Fact]
    public async Task Marketing_Consent_Should_Default_To_Off_And_Not_Block_Acceptance()
    {
        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(Guid.NewGuid()))
            {
                var profile = await _appService.AcceptTermsAsync(new AcceptTermsDto
                {
                    Version = _currentVersion
                });

                profile.TermsVersion.ShouldBe(_currentVersion);
                profile.MarketingConsent.ShouldBeFalse();
            }
        });
    }

    /// <summary>KVKK: verilen izin geri çekilebilmeli ve bu, sözleşme onayını bozmamalı.</summary>
    [Fact]
    public async Task Marketing_Consent_Should_Be_Withdrawable_Without_Losing_The_Terms_Acceptance()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                await _appService.AcceptTermsAsync(new AcceptTermsDto
                {
                    Version = _currentVersion,
                    MarketingConsent = true
                });

                var profile = await _appService.UpdateMarketingConsentAsync(false);

                profile.MarketingConsent.ShouldBeFalse();
                profile.TermsVersion.ShouldBe(_currentVersion);
                profile.TermsAcceptedAt.ShouldNotBeNull();
            }
        });
    }

    /// <summary>
    /// IP kaydının kaynağı <c>HttpContext.Connection.RemoteIpAddress</c>'tir. ForwardedHeaders
    /// middleware'i proxy arkasında TAM OLARAK bu değeri gerçek istemcinin IP'siyle değiştirir,
    /// bu yüzden X-Forwarded-For elle okunmaz. Burada o alanı doldurup kaydedildiğini
    /// doğruluyoruz; middleware'in kendisi ASP.NET tarafına ait ve WebModule'de yapılandırılmış.
    /// </summary>
    [Fact]
    public async Task AcceptTermsAsync_Should_Record_The_Client_Ip_From_The_Connection()
    {
        var tenantId = Guid.NewGuid();
        var clientIp = IPAddress.Parse("203.0.113.42");

        var httpContext = new DefaultHttpContext();
        httpContext.Connection.RemoteIpAddress = clientIp;
        _httpContextAccessor.HttpContext = httpContext;

        try
        {
            await WithUnitOfWorkAsync(async () =>
            {
                using (_currentTenant.Change(tenantId))
                {
                    await _appService.AcceptTermsAsync(new AcceptTermsDto { Version = _currentVersion });
                }
            });

            await WithUnitOfWorkAsync(async () =>
            {
                using (_currentTenant.Change(tenantId))
                {
                    var manager = GetRequiredService<TenantProfileManager>();
                    var profile = await manager.FindForCurrentTenantAsync();

                    profile.ShouldNotBeNull();
                    profile.TermsAcceptedIp.ShouldBe(clientIp.ToString());
                }
            });
        }
        finally
        {
            _httpContextAccessor.HttpContext = null;
        }
    }

    /// <summary>
    /// Sürüm ilerlediğinde eski onay yeni sürüm için geçerli SAYILMAMALI - REST-270'teki
    /// CompleteAsync ve ileride kurulacak "yeniden onay iste" mekanizması buna dayanacak.
    /// </summary>
    [Fact]
    public void HasAcceptedTerms_Should_Not_Accept_An_Older_Acceptance_For_A_New_Version()
    {
        var profile = new TenantProfile(Guid.NewGuid(), Guid.NewGuid());

        profile.AcceptTerms("2026-08-01", DateTime.Now, "203.0.113.42", Guid.NewGuid(), marketingConsent: false);

        profile.HasAcceptedTerms("2026-08-01").ShouldBeTrue();
        profile.HasAcceptedTerms("2027-01-01").ShouldBeFalse();
    }

    [Fact]
    public void HasAcceptedTerms_Should_Be_False_When_Nothing_Was_Accepted()
    {
        var profile = new TenantProfile(Guid.NewGuid(), Guid.NewGuid());

        profile.HasAcceptedTerms("2026-08-01").ShouldBeFalse();
    }

    /// <summary>Onay verisi profilin diğer bölümlerini etkilememeli.</summary>
    [Fact]
    public async Task AcceptTermsAsync_Should_Not_Touch_The_Other_Sections()
    {
        var tenantId = Guid.NewGuid();

        await WithUnitOfWorkAsync(async () =>
        {
            using (_currentTenant.Change(tenantId))
            {
                await _appService.UpdateContactAsync(new UpdateTenantProfileContactDto
                {
                    FullName = "Ayşe Yılmaz",
                    Email = "ayse@example.com",
                    Phone = "05321112233"
                });

                var profile = await _appService.AcceptTermsAsync(new AcceptTermsDto { Version = _currentVersion });

                profile.ContactFullName.ShouldBe("Ayşe Yılmaz");
                profile.ContactPhone.ShouldBe("+905321112233");
                profile.CompletionPercentage.ShouldBe(20);
            }
        });
    }
}
